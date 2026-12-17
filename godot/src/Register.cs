// Tells Godot about the WooraPlayer class: its methods, properties and signals.
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Woora.Godot
{
    delegate Variant Body(WooraPlayer self, ReadOnlySpan<Variant> args);

    /// <summary>A method as Godot sees it. Any is a Variant of any type.</summary>
    sealed class Method
    {
        public string Name; public VT Returns; public (string name, VT type, bool any)[] Args; public Variant[] Defaults; public Body Body;
    }

    static unsafe class Register
    {
        const string Class = "WooraPlayer"; const uint Usual = 6, AnyType = 1 << 17; // PROPERTY_USAGE_DEFAULT, PROPERTY_USAGE_NIL_IS_VARIANT
        static void* library; static Method[] methods;

        [StructLayout(LayoutKind.Sequential)] struct PropertyInfo { public int Type; public long* Name, ClassName; public uint Hint; public long* HintString; public uint Usage; }
        [StructLayout(LayoutKind.Sequential)]
        struct MethodInfo
        {
            public long* Name; public void* Data, Call, PtrCall; public uint Flags; public byte HasReturn; public PropertyInfo* Return; public int ReturnMeta;
            public uint ArgCount; public PropertyInfo* Args; public int* ArgMeta; public uint DefaultCount; public Variant** Defaults;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ClassInfo // GDExtensionClassCreationInfo4
        {
            public byte Virtual, Abstract, Exposed, Runtime; public void* Icon, Set, Get, List, FreeList, CanRevert, Revert, Validate, Notification, Text, Reference, Unreference, Create, Free, Recreate, GetVirtual, VirtualData, CallVirtual, Data;
        }
        [StructLayout(LayoutKind.Sequential)] struct Initialization { public int Level; public void* Data, Start, Stop; }

        [UnmanagedCallersOnly(EntryPoint = "woora_init")]
        static byte Init(void* getProc, void* lib, Initialization* to)
        {
            try { Gd.Load(getProc); library = lib; to->Level = 2; to->Data = null; to->Start = (delegate* unmanaged<void*, int, void>)&Start; to->Stop = (delegate* unmanaged<void*, int, void>)&Stop; return 1; }
            catch (Exception e) { Console.Error.WriteLine("woora: " + e.Message); return 0; }
        }
        [UnmanagedCallersOnly] static void Start(void* _, int level) { if (level == 2) try { Classes(); } catch (Exception e) { Gd.Error("woora could not start: " + e.Message); } } // 2: the level of scenes
        [UnmanagedCallersOnly]
        static void Stop(void* _, int level)
        {
            if (level != 2) return;
            try { ((delegate* unmanaged<void*, long*, void>)Gd.Proc("classdb_unregister_extension_class"))(library, Gd.Name(Class)); Shaders.Free(); foreach (var m in methods) foreach (var d in m.Defaults) d.Dispose(); Gd.Unload(); }
            catch (Exception e) { Gd.Error(e.Message); }
        }

        static void Classes()
        {
            var c = new ClassInfo { Exposed = 1, Create = (delegate* unmanaged<void*, byte, void*>)&Create, Free = (delegate* unmanaged<void*, void*, void>)&Free, Notification = (delegate* unmanaged<void*, int, byte, void>)&Notify };
            ((delegate* unmanaged<void*, long*, long*, ClassInfo*, void>)Gd.Proc("classdb_register_extension_class4"))(library, Gd.Name(Class), Gd.Name("Node2D"), &c);
            methods = WooraPlayer.Methods(); for (int i = 0; i < methods.Length; i++) Add(methods[i], i);
            foreach (var p in WooraPlayer.Properties)
            {
                long hint = Gd.NewString(p.hint); var info = new PropertyInfo { Type = (int)p.type, Name = Gd.Name(p.name), ClassName = Gd.Name(""), Hint = p.kind, HintString = &hint, Usage = p.saved ? Usual : 0 };
                ((delegate* unmanaged<void*, long*, PropertyInfo*, long*, long*, void>)Gd.Proc("classdb_register_extension_class_property"))(library, Gd.Name(Class), &info, Gd.Name("set_" + p.name), Gd.Name("get_" + p.name));
                Gd.Free(VT.String, &hint);
            }
            var args = stackalloc PropertyInfo[8];
            foreach (var s in WooraPlayer.Signals)
            {
                long empty = Gd.NewString(""); for (int i = 0; i < s.args.Length; i++) args[i] = Info(s.args[i].name, s.args[i].type, s.args[i].type == VT.Nil, &empty);
                ((delegate* unmanaged<void*, long*, long*, PropertyInfo*, long, void>)Gd.Proc("classdb_register_extension_class_signal"))(library, Gd.Name(Class), Gd.Name(s.name), args, s.args.Length); Gd.Free(VT.String, &empty);
            }
        }
        static PropertyInfo Info(string name, VT type, bool any, long* empty) => new PropertyInfo { Type = (int)type, Name = Gd.Name(name), ClassName = Gd.Name(""), HintString = empty, Usage = any ? Usual | AnyType : Usual };

        static void Add(Method m, int index)
        {
            long empty = Gd.NewString(""); int n = m.Args.Length, d = m.Defaults.Length; var args = stackalloc PropertyInfo[n + 1]; var meta = stackalloc int[n + 1]; var ret = Info("", m.Returns, false, &empty); var at = stackalloc Variant*[d + 1];
            for (int i = 0; i < n; i++) { args[i] = Info(m.Args[i].name, m.Args[i].type, m.Args[i].any, &empty); meta[i] = 0; }
            fixed (Variant* v = m.Defaults)
            {
                for (int i = 0; i < d; i++) at[i] = v + i;
                var info = new MethodInfo
                {
                    Name = Gd.Name(m.Name), Data = (void*)(nint)index, Call = (delegate* unmanaged<void*, void*, Variant**, long, Variant*, CallError*, void>)&Call, PtrCall = (delegate* unmanaged<void*, void*, void**, void*, void>)&PtrCall, Flags = 1,
                    HasReturn = m.Returns != VT.Nil ? (byte)1 : (byte)0, Return = &ret, ArgCount = (uint)n, Args = args, ArgMeta = meta, DefaultCount = (uint)d, Defaults = at
                };
                ((delegate* unmanaged<void*, long*, MethodInfo*, void>)Gd.Proc("classdb_register_extension_class_method"))(library, Gd.Name(Class), &info);
            }
            Gd.Free(VT.String, &empty);
        }

        static WooraPlayer Of(void* instance) => (WooraPlayer)GCHandle.FromIntPtr((IntPtr)instance).Target;

        [UnmanagedCallersOnly]
        static void* Create(void* _, byte announce)
        {
            var o = ((delegate* unmanaged<long*, void*>)Gd.Proc("classdb_construct_object2"))(Gd.Name("Node2D")); var p = new WooraPlayer((IntPtr)o);
            ((delegate* unmanaged<void*, long*, void*, void>)Gd.Proc("object_set_instance"))(o, Gd.Name(Class), (void*)GCHandle.ToIntPtr(GCHandle.Alloc(p)));
            if (announce != 0) try { Gd.Do(p.Self, "notification", 0); } catch (Exception e) { Gd.Error(e.Message); } // NOTIFICATION_POSTINITIALIZE
            return o;
        }
        [UnmanagedCallersOnly]
        static void Free(void* _, void* instance) { try { Of(instance).Gone(); } catch (Exception e) { Gd.Error(e.Message); } GCHandle.FromIntPtr((IntPtr)instance).Free(); }
        [UnmanagedCallersOnly]
        static void Notify(void* instance, int what, byte reversed) { try { Of(instance).Notified(what); } catch (Exception e) { Gd.Error(e.Message); } }

        static Variant Run(Method m, void* instance, ReadOnlySpan<Variant> args)
        {
            try { return m.Body(Of(instance), args); }
            catch (Exception e) { Gd.Error($"{m.Name}: {e.Message}"); return Nothing(m); } // a wrong name must not take the game down
        }
        static Variant Nothing(Method m)
        {
            if (m.Returns == VT.Nil) return default; var bits = stackalloc long[8]; new Span<long>(bits, 8).Clear(); bool held = m.Returns == VT.String || m.Returns >= VT.Dictionary;
            if (m.Returns == VT.String) bits[0] = Gd.NewString(""); else if (held) Gd.New(m.Returns, bits); var v = Variant.From(m.Returns, bits); if (held) Gd.Free(m.Returns, bits); return v;
        }

        [UnmanagedCallersOnly]
        static void Call(void* data, void* instance, Variant** args, long count, Variant* result, CallError* error)
        {
            var m = methods[(int)(nint)data]; int n = m.Args.Length, need = n - m.Defaults.Length; *error = default;
            if (count > n) { error->Error = 3; error->Expected = n; return; }
            if (count < need) { error->Error = 4; error->Expected = need; return; }
            var a = new Variant[n]; // borrowed: whoever calls frees them
            for (int i = 0; i < n; i++)
            {
                a[i] = i < count ? *args[i] : m.Defaults[i - need]; var t = m.Args[i].type; if (m.Args[i].any || a[i].Type == t) continue;
                bool number(VT x) => x == VT.Int || x == VT.Float || x == VT.Bool; bool text(VT x) => x == VT.String || x == VT.StringName;
                if (number(t) && number(a[i].Type) || text(t) && text(a[i].Type)) continue;
                error->Error = 2; error->Argument = i; error->Expected = (int)t; return;
            }
            *result = Run(m, instance, a);
        }

        [UnmanagedCallersOnly]
        static void PtrCall(void* data, void* instance, void** args, void* result)
        {
            var m = methods[(int)(nint)data]; int n = m.Args.Length; var a = new Variant[n];
            for (int i = 0; i < n; i++) a[i] = m.Args[i].any ? ((Variant*)args[i])->Copy() : Variant.From(m.Args[i].type, args[i]);
            var r = Run(m, instance, a); foreach (ref var v in a.AsSpan()) v.Dispose();
            if (m.Returns != VT.Nil) { if (m.Returns == VT.String || m.Returns >= VT.Dictionary) Gd.Free(m.Returns, result); r.To(m.Returns, result); }
            r.Dispose();
        }
    }
}
