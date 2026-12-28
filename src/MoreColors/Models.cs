using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace MoreColors
{
    // AgentModel.cosmeticDefs is an array of structs, so its material arrays are swapped through raw element pointers.
    internal static unsafe class Models
    {
        static int _state;
        static int _defs, _elem, _male, _female;

        static bool Resolve()
        {
            if (_state != 0) return _state > 0;
            _state = -1;
            IntPtr model = Il2CppClassPointerStore<AgentModel>.NativeClassPtr;
            IntPtr def = Il2CppClassPointerStore<AgentModel.CosmeticDef>.NativeClassPtr;
            int header = 2 * IntPtr.Size;
            _defs = Offset(model, "cosmeticDefs");
            _male = Offset(def, "maleMaterials") - header;
            _female = Offset(def, "femaleMaterials") - header;
            uint align = 0;
            _elem = IL2CPP.il2cpp_class_value_size(def, ref align);
            if (_defs <= 0 || _male < 0 || _female < 0 || _elem <= 0)
            {
                Plugin.L.LogError("AgentModel cosmetic layout not found; cosmetics keep vanilla colours.");
                return false;
            }
            _state = 1;
            return true;
        }

        static int Offset(IntPtr klass, string field)
        {
            IntPtr f = IL2CPP.GetIl2CppField(klass, field);
            return f == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(f);
        }

        // Before the game colours a model: grow its cosmetic material arrays so every colour index resolves.
        internal static void Prepare(AgentModel m)
        {
            if (!Lib.Ensure() || m == null || !Resolve()) return;
            IntPtr arr = *(IntPtr*)(m.Pointer + _defs);
            if (arr == IntPtr.Zero) return;
            int len = (int)*(ulong*)(arr + 3 * IntPtr.Size);
            byte* e = (byte*)arr + 4 * IntPtr.Size;
            for (int i = 0; i < len; i++, e += _elem)
            {
                Slot(arr, (IntPtr*)(e + _male));
                Slot(arr, (IntPtr*)(e + _female));
            }
        }

        static void Slot(IntPtr owner, IntPtr* slot)
        {
            IntPtr cur = *slot;
            if (cur == IntPtr.Zero || (int)*(ulong*)(cur + 3 * IntPtr.Size) != Palette.Vanilla) return;
            var grown = Lib.Materials(new Il2CppReferenceArray<Material>(cur));
            if (grown.Pointer != cur) IL2CPP.il2cpp_gc_wbarrier_set_field(owner, (IntPtr)slot, grown.Pointer);
        }

        // After the game coloured a model: recolour what it ended up showing.
        internal static void Finish(AgentModel m)
        {
            if (m == null) return;
            int ci = m.colourIndex;
            if (!Palette.IsExtra(ci) || !Lib.Ensure()) return;
            Bank.BakeRenderers(m);
            Lib.UseColour(ci);
        }
    }
}
