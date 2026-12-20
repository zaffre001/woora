"""For ComfyUI, which loads this file when the whole of woora is in custom_nodes, as ComfyUI-Manager and the Comfy Registry put it
there. The nodes are in comfyui/: see comfyui/README.md. Nothing else in woora is Python."""
from .comfyui import NODE_CLASS_MAPPINGS, NODE_DISPLAY_NAME_MAPPINGS

__all__ = ["NODE_CLASS_MAPPINGS", "NODE_DISPLAY_NAME_MAPPINGS"]
