"""Attention that fits in memory, for See-through on Apple silicon.

MPS has no flash attention, so a batch of about 13 part frames builds the whole attention matrix at once: 50 GB and more at
1280 px. Computing it a few frames at a time gives the same result with a bounded peak."""
import torch
import torch.nn.functional as F
from diffusers.models.attention_processor import AttnProcessor2_0

MAX_ELEMENTS = 5e8  # elements of the attention matrix in one call, about 1 GB in bf16


def chunked_sdpa(q, k, v, attn_mask=None, dropout_p=0.0, is_causal=False, **kw):
    if q.ndim != 4 or attn_mask is not None or is_causal:
        return _sdpa(q, k, v, attn_mask=attn_mask, dropout_p=dropout_p, is_causal=is_causal, **kw)
    b, h, n, m = q.shape[0], q.shape[1], q.shape[2], k.shape[2]
    if b * h * n * m <= MAX_ELEMENTS:
        return _sdpa(q, k, v, dropout_p=dropout_p, **kw)
    # each query row is independent, so splitting by batch, then by query, is exact
    step = max(1, int(MAX_ELEMENTS // (h * n * m)))
    rows = n if h * n * m <= MAX_ELEMENTS else max(1, int(MAX_ELEMENTS // (h * m)))
    out = []
    for i in range(0, b, step):
        qi, ki, vi = q[i:i + step], k[i:i + step], v[i:i + step]
        out.append(torch.cat([_sdpa(qi[:, :, j:j + rows], ki, vi, dropout_p=dropout_p, **kw)
                              for j in range(0, n, rows)], dim=2))
    return torch.cat(out)


_sdpa = F.scaled_dot_product_attention


class ChunkedAttnProcessor(AttnProcessor2_0):
    """AttnProcessor2_0 whose attention is computed in pieces, only in the model it is set on."""

    def __call__(self, attn, hidden_states, encoder_hidden_states=None, attention_mask=None, temb=None):
        prev = F.scaled_dot_product_attention
        F.scaled_dot_product_attention = chunked_sdpa
        try:
            return super().__call__(attn, hidden_states, encoder_hidden_states, attention_mask, temb)
        finally:
            F.scaled_dot_product_attention = prev


def _free():
    if torch.backends.mps.is_available():
        torch.mps.synchronize()
        torch.mps.empty_cache()


def _free_around(module):
    """Releases the buffers MPS keeps, before and after each call, so that sampling and decoding do not add up."""
    if getattr(module, "_woora_lowmem", False):
        return
    forward = module.forward

    def wrapped(*args, **kwargs):
        _free()
        try:
            return forward(*args, **kwargs)
        finally:
            _free()

    module.forward = wrapped
    module._woora_lowmem = True


def apply(pipeline):
    pipeline.unet.set_attn_processor(ChunkedAttnProcessor())
    if getattr(pipeline, "vae", None) is not None:
        pipeline.vae.set_attn_processor(ChunkedAttnProcessor())
    decoder = getattr(getattr(pipeline, "trans_vae", None), "decoder", None)
    if decoder is not None:
        for m in decoder.modules():
            if hasattr(m, "set_processor") and hasattr(m, "to_q"):
                m.set_processor(ChunkedAttnProcessor())
        _free_around(decoder)
    return pipeline
