// The part of Godot's C interface that the node needs. Calls go through Variants, so no table of method hashes has to fit the version of Godot.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Woora.Godot
{
    enum VT { Nil, Bool, Int, Float, String, Vector2, Rect2 = 7, Transform2D = 11, Color = 20, StringName = 21, Rid = 23, Object = 24, Dictionary = 27, Array = 28, Bytes = 29, Ints = 30, Floats = 32, Strings = 34, Vector2s = 35 }

    [StructLayout(LayoutKind.Sequential)] struct Vec2 { public float X, Y; public Vec2(float x, float y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public float X, Y, W, H; }
    [StructLayout(LayoutKind.Sequential)] struct Rgba { public float R, G, B, A; }
    /// <summary>Godot's Transform2D: the x axis, the y axis and the origin.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Xform
    {
        public float Xx, Xy, Yx, Yy, Ox, Oy;
        public Vec2 Apply(float x, float y) => new Vec2(Xx * x + Yx * y + Ox, Xy * x + Yy * y + Oy);
        public float Det => Xx * Yy - Xy * Yx;
        /// <summary>A direction in the world as one of this transform. Nothing if it is squashed flat.</summary>
        public Vec2 Back(float x, float y) { float d = Det; return d == 0 ? default : new Vec2((Yy * x - Yx * y) / d, (Xx * y - Xy * x) / d); }
        public static Xform operator *(in Xform a, in Xform b)
        {
            var o = a.Apply(b.Ox, b.Oy);
            return new Xform { Xx = a.Xx * b.Xx + a.Yx * b.Xy, Xy = a.Xy * b.Xx + a.Yy * b.Xy, Yx = a.Xx * b.Yx + a.Yx * b.Yy, Yy = a.Xy * b.Yx + a.Yy * b.Yy, Ox = o.X, Oy = o.Y };
        }
    }

    /// <summary>A Godot value. Whoever gets one from Call or Of frees it; Call frees its arguments.</summary>
    [StructLayout(LayoutKind.Sequential)] unsafe struct Variant : IDisposable
    {
        long type, a, b;
        public readonly VT Type => (VT)(int)type;
        public void Dispose() { if ((int)type > 3) fixed (Variant* p = &this) Gd.VariantDestroy(p); this = default; }

        /// <summary>A variant with a copy of what is at p, which has the layout Godot gives that type.</summary>
        public static Variant From(VT t, void* p) { Variant v; Gd.FromType[(int)t](&v, p); return v; }
        /// <summary>Writes the value to p, which must hold nothing that needs to be freed. Converts between numbers, and between kinds of text.</summary>
        public readonly void To(VT t, void* p) { fixed (Variant* v = &this) Gd.ToType[(int)t](p, v); }
        public readonly Variant Copy() { Variant v; fixed (Variant* p = &this) Gd.VariantNewCopy(&v, p); return v; }

        public static implicit operator Variant(bool v) { byte x = v ? (byte)1 : (byte)0; return From(VT.Bool, &x); }
        public static implicit operator Variant(long v) => From(VT.Int, &v);
        public static implicit operator Variant(int v) => (long)v;
        public static implicit operator Variant(double v) => From(VT.Float, &v);
        public static implicit operator Variant(Vec2 v) => From(VT.Vector2, &v);
        public static implicit operator Variant(Rect v) => From(VT.Rect2, &v);
        public static implicit operator Variant(Xform v) => From(VT.Transform2D, &v);
        public static implicit operator Variant(Rgba v) => From(VT.Color, &v);
        public static implicit operator Variant(Rid v) => From(VT.Rid, &v);
        public static implicit operator Variant(string v) { long s = Gd.NewString(v ?? ""); var r = From(VT.String, &s); Gd.Free(VT.String, &s); return r; }
        public static Variant Object(IntPtr o) => From(VT.Object, &o);

        public readonly bool Bool { get { byte x = 0; To(VT.Bool, &x); return x != 0; } }
        public readonly long Int { get { long x = 0; To(VT.Int, &x); return x; } }
        public readonly float Float { get { double x = 0; To(VT.Float, &x); return (float)x; } }
        public readonly Vec2 Vector2 { get { Vec2 x = default; To(VT.Vector2, &x); return x; } }
        public readonly Xform Transform { get { Xform x = default; To(VT.Transform2D, &x); return x; } }
        public readonly Rgba Color { get { Rgba x = default; To(VT.Color, &x); return x; } }
        public readonly Rid Rid { get { Rid x = default; To(VT.Rid, &x); return x; } }
        public readonly bool IsNull { get { if (Type == VT.Nil) return true; if (Type != VT.Object) return false; IntPtr x = default; To(VT.Object, &x); return x == IntPtr.Zero; } }
        /// <summary>String or StringName. Empty for anything else.</summary>
        public readonly string Text { get { if (Type != VT.String && Type != VT.StringName) return ""; long s = 0; To(VT.String, &s); var t = Gd.ReadString(&s); Gd.Free(VT.String, &s); return t; } }

        public static Variant Strings(IEnumerable<string> all)
        {
            var bits = stackalloc long[2]; Gd.New(VT.Strings, bits); var v = From(VT.Strings, bits); Gd.Free(VT.Strings, bits);
            foreach (var s in all) Gd.Call(v, "push_back", s).Dispose(); return v;
        }
        /// <summary>The entries of a Dictionary, as text.</summary>
        public readonly List<(string, string)> Pairs()
        {
            var r = new List<(string, string)>(); if (Type != VT.Dictionary) return r; using var keys = Gd.Call(this, "keys"); using var count = Gd.Call(keys, "size");
            for (int i = 0; i < count.Int; i++) { using var k = Gd.Call(keys, "get", i); using var v = Gd.Call(this, "get", k.Copy()); r.Add((k.Text, v.Text)); }
            return r;
        }
    }

    /// <summary>The handle of something in the RenderingServer.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Rid { public ulong Id; }

    /// <summary>A packed array whose memory is written directly. When Godot still holds the last contents, writing gets a copy of its own.</summary>
    sealed unsafe class Packed : IDisposable
    {
        readonly VT type; long* bits; public int Length { get; private set; }
        public Packed(VT type, int length) { this.type = type; bits = (long*)NativeMemory.AllocZeroed(16); Gd.New(type, bits); Length = length; Gd.Resize(type, bits, length); }
        public void* Write() => Length == 0 ? null : Gd.At(type, bits);
        public Variant Value => Variant.From(type, bits);
        public void Dispose() { if (bits == null) return; Gd.Free(type, bits); NativeMemory.Free(bits); bits = null; }
    }

    [StructLayout(LayoutKind.Sequential)] struct CallError { public int Error, Argument, Expected; }

    static unsafe class Gd
    {
        static delegate* unmanaged<byte*, void*> proc;
        static delegate* unmanaged<void*, byte*, long, void> stringNameNew;
        static delegate* unmanaged<void*, byte*, long, void> stringNew;
        static delegate* unmanaged<void*, byte*, long, long> stringToUtf8;
        static delegate* unmanaged<Variant*, long*, Variant**, long, Variant*, CallError*, void> variantCall;
        static delegate* unmanaged<byte*, byte*, byte*, int, byte, void> printError, printWarning;
        static delegate* unmanaged<void*, long, void*> bytesAt, intsAt, vector2sAt, floatsAt;
        public static delegate* unmanaged<Variant*, void> VariantDestroy;
        public static delegate* unmanaged<Variant*, Variant*, void> VariantNewCopy;
        public static readonly delegate* unmanaged<Variant*, void*, void>[] FromType = new delegate* unmanaged<Variant*, void*, void>[39];
        public static readonly delegate* unmanaged<void*, Variant*, void>[] ToType = new delegate* unmanaged<void*, Variant*, void>[39];
        static readonly delegate* unmanaged<void*, void>[] free = new delegate* unmanaged<void*, void>[39];
        static readonly delegate* unmanaged<void*, void**, void>[] make = new delegate* unmanaged<void*, void**, void>[39];
        static readonly Dictionary<string, IntPtr> names = new Dictionary<string, IntPtr>(); // StringNames, kept as long as the library

        public static void* Proc(string name) { fixed (byte* p = Encoding.UTF8.GetBytes(name + "\0")) { var f = proc(p); if (f == null) throw new InvalidOperationException("this Godot has no " + name); return f; } }

        public static void Load(void* getProc)
        {
            proc = (delegate* unmanaged<byte*, void*>)getProc;
            stringNameNew = (delegate* unmanaged<void*, byte*, long, void>)Proc("string_name_new_with_utf8_chars_and_len"); stringNew = (delegate* unmanaged<void*, byte*, long, void>)Proc("string_new_with_utf8_chars_and_len");
            stringToUtf8 = (delegate* unmanaged<void*, byte*, long, long>)Proc("string_to_utf8_chars");
            variantCall = (delegate* unmanaged<Variant*, long*, Variant**, long, Variant*, CallError*, void>)Proc("variant_call");
            VariantDestroy = (delegate* unmanaged<Variant*, void>)Proc("variant_destroy"); VariantNewCopy = (delegate* unmanaged<Variant*, Variant*, void>)Proc("variant_new_copy");
            printError = (delegate* unmanaged<byte*, byte*, byte*, int, byte, void>)Proc("print_error"); printWarning = (delegate* unmanaged<byte*, byte*, byte*, int, byte, void>)Proc("print_warning");
            bytesAt = (delegate* unmanaged<void*, long, void*>)Proc("packed_byte_array_operator_index"); intsAt = (delegate* unmanaged<void*, long, void*>)Proc("packed_int32_array_operator_index");
            floatsAt = (delegate* unmanaged<void*, long, void*>)Proc("packed_float32_array_operator_index"); vector2sAt = (delegate* unmanaged<void*, long, void*>)Proc("packed_vector2_array_operator_index");
            var from = (delegate* unmanaged<int, void*>)Proc("get_variant_from_type_constructor"); var to = (delegate* unmanaged<int, void*>)Proc("get_variant_to_type_constructor");
            var destroy = (delegate* unmanaged<int, void*>)Proc("variant_get_ptr_destructor"); var construct = (delegate* unmanaged<int, int, void*>)Proc("variant_get_ptr_constructor");
            foreach (var t in Enum.GetValues<VT>())
            {
                int i = (int)t; if (i == 0) continue;
                FromType[i] = (delegate* unmanaged<Variant*, void*, void>)from(i); ToType[i] = (delegate* unmanaged<void*, Variant*, void>)to(i);
                if (t == VT.String || t == VT.StringName || t >= VT.Dictionary) free[i] = (delegate* unmanaged<void*, void>)destroy(i);
                if (t >= VT.Dictionary) make[i] = (delegate* unmanaged<void*, void**, void>)construct(i, 0);
            }
        }

        public static long* Name(string s)
        {
            if (names.TryGetValue(s, out var p)) return (long*)p;
            var n = (long*)NativeMemory.AllocZeroed(8); var b = Encoding.UTF8.GetBytes(s); fixed (byte* c = b) stringNameNew(n, c, b.Length); names[s] = (IntPtr)n; return n;
        }
        /// <summary>Gives the names back to Godot, which otherwise counts them as lost.</summary>
        public static void Unload() { foreach (var n in names.Values) { Free(VT.StringName, (void*)n); NativeMemory.Free((void*)n); } names.Clear(); }

        public static long NewString(string s) { long r = 0; var b = Encoding.UTF8.GetBytes(s); fixed (byte* p = b) stringNew(&r, p, b.Length); return r; }
        public static string ReadString(void* s)
        {
            int n = (int)stringToUtf8(s, null, 0); if (n <= 0) return ""; var b = new byte[n]; fixed (byte* p = b) stringToUtf8(s, p, n); return Encoding.UTF8.GetString(b);
        }
        public static void Free(VT t, void* p) => free[(int)t](p);
        public static void New(VT t, void* p) => make[(int)t](p, null);
        public static void* At(VT t, void* p) => t == VT.Bytes ? bytesAt(p, 0) : t == VT.Ints ? intsAt(p, 0) : t == VT.Floats ? floatsAt(p, 0) : vector2sAt(p, 0);
        /// <summary>The array must not have been used yet.</summary>
        public static void Resize(VT t, long* p, int n)
        {
            // Variants of packed arrays share the array inside, so the one that was resized is read back
            var v = Variant.From(t, p); Call(v, "resize", n).Dispose(); Free(t, p); p[0] = p[1] = 0; v.To(t, p); v.Dispose();
        }

        /// <summary>Calls a method and frees the arguments. Throws when Godot does not take the call.</summary>
        public static Variant Call(in Variant self, string method, params ReadOnlySpan<Variant> args)
        {
            Variant r = default; CallError e = default; var at = stackalloc Variant*[args.Length + 1];
            fixed (Variant* s = &self) fixed (Variant* a = args)
            {
                for (int i = 0; i < args.Length; i++) at[i] = a + i;
                variantCall(s, Name(method), at, args.Length, &r, &e);
                for (int i = 0; i < args.Length; i++) if ((int)a[i].Type > 3) VariantDestroy(a + i);
            }
            if (e.Error != 0) throw new InvalidOperationException($"Godot refused {method}: error {e.Error}, argument {e.Argument}");
            return r;
        }
        public static Variant CallStatic(string type, string method, params ReadOnlySpan<Variant> args)
        {
            var all = new Variant[args.Length + 2]; all[0] = type; all[1] = method; args.CopyTo(all.AsSpan(2)); return Call(Singleton("ClassDB"), "class_call_static", all);
        }
        public static void Do(in Variant self, string method, params ReadOnlySpan<Variant> args) => Call(self, method, args).Dispose();

        public static Variant Singleton(string name) => Variant.Object((IntPtr)((delegate* unmanaged<long*, void*>)Proc("global_get_singleton"))(Name(name)));

        public static void Error(string text) => Print(text, printError);
        public static void Warn(string text) => Print(text, printWarning);
        static void Print(string text, delegate* unmanaged<byte*, byte*, byte*, int, byte, void> how)
        {
            fixed (byte* t = Encoding.UTF8.GetBytes(text + "\0")) fixed (byte* n = "WooraPlayer\0"u8) how(t, n, n, 0, 0);
        }
    }
}
