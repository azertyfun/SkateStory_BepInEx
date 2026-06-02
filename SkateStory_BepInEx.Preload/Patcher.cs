using System;
using System.Diagnostics;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using System.Collections;
using System.Collections.Generic;

/*
 * Rewired and Animancer have both been stripped, as have the Unity and corlib
 * DLLs.
 *
 * When replacing the Unity/corlib DLLs with their unstripped variants, this
 * makes them incompatible with the stripped variants of Rewired/Animancer.
 *
 * When launching the game, you'll get a nice error like this one:
 *
 * Rewired: An exception occurred during initialization. Input will not function.
 * Exception:
 * System.TypeLoadException: Could not find method '.ctor' due to a type load error: VTable setup of type Rewired.Utils.Classes.Data.ADictionary`2[TKey,TValue] failed assembly:S:\common\Skate Story\SkateStory_Data\Managed\Rewired_Core.dll type:ADictionary`2 member:(null)
 *
 * The problem is that some classes inherit System.* classes, but some of the
 * abstract functions have been stripped.
 * The solution is simple (but not so easy): For each affected class,
 * re-implement the stripped methods so the VTable builds and matches the
 * unstripped variants.
 *
 * Thankfully, in practice this only affects a handful of classes:
 * * Rewired.Utils.Classes.Data.ADictionary`2
 * * Rewired.Utils.Classes.Data.IndexedDictionary`2
 * * Rewired.Utils.Classes.Data.AList`1
 * * Rewired.Utils.Classes.Data.MappedArray`1
 * * Animancer.Key
 */

public class Patcher
{
    // See https://docs.bepinex.dev/v5.4.21/articles/dev_guide/preloader_patchers.html
    public static IEnumerable<string> TargetDLLs { get; } = new[] {"Rewired_Core.dll", "Animancer.dll"};

    public static void Patch(ref AssemblyDefinition assembly)
    {
        if (assembly.Name.Name == "Rewired_Core") {
            PatchRewired(ref assembly);
        } else if (assembly.Name.Name == "Animancer") {
            PatchAnimancer(ref assembly);
        } else {
            throw new NotImplementedException();
        }
    }

    private static void PatchRewired(ref AssemblyDefinition assembly)
    {
        var mod = assembly.Modules[0];

        var adict = mod.GetType("Rewired.Utils.Classes.Data.ADictionary`2");
        var idict = mod.GetType("Rewired.Utils.Classes.Data.IndexedDictionary`2");

        AddBool(ref assembly, ref adict, "IsReadOnly", false);
        AddBool(ref assembly, ref idict, "IsReadOnly", false);
        AddBool(ref assembly, ref adict, "IsFixedSize", false);
        AddBool(ref assembly, ref idict, "IsFixedSize", false);
        AddBool(ref assembly, ref adict, "IsSynchronized", false);
        AddBool(ref assembly, ref idict, "IsSynchronized", false);

        TypeDefinition ADictKeyCollection = null;
        TypeDefinition ADictValueCollection = null;
        foreach (TypeDefinition t in adict.NestedTypes) {
            if (t.Name == "KeyCollection") {
                ADictKeyCollection = t;
            } else if (t.Name == "ValueCollection") {
                ADictValueCollection = t;
            }
        }
        Debug.Assert(ADictKeyCollection != null);
        Debug.Assert(ADictValueCollection != null);
        AddBool(ref assembly, ref ADictKeyCollection, "IsReadOnly", true);
        AddBool(ref assembly, ref ADictKeyCollection, "IsSynchronized", true);
        AddBool(ref assembly, ref ADictValueCollection, "IsReadOnly", true);
        AddBool(ref assembly, ref ADictValueCollection, "IsSynchronized", true);

        GenericParameter ADictTKey = adict.GenericParameters[0];
        GenericParameter ADictTValue = adict.GenericParameters[1];
        Debug.Assert(ADictTKey != null);
        Debug.Assert(ADictTValue != null);
        AddKVGetter(ref assembly, ref adict, ref ADictTKey, ref ADictKeyCollection, "Keys");
        AddKVGetter(ref assembly, ref adict, ref ADictTValue, ref ADictValueCollection, "Values");

        TypeDefinition IDictKeyCollection = null;
        TypeDefinition IDictValueCollection = null;
        foreach (TypeDefinition t in idict.NestedTypes) {
            if (t.Name == "KeyCollection") {
                IDictKeyCollection = t;
            } else if (t.Name == "ValueCollection") {
                IDictValueCollection = t;
            }
        }
        Debug.Assert(IDictKeyCollection != null);
        Debug.Assert(IDictValueCollection != null);
        AddBool(ref assembly, ref IDictKeyCollection, "IsReadOnly", true);
        AddBool(ref assembly, ref IDictKeyCollection, "IsSynchronized", true);
        AddBool(ref assembly, ref IDictValueCollection, "IsReadOnly", true);
        AddBool(ref assembly, ref IDictValueCollection, "IsSynchronized", true);

        GenericParameter IDictTKey = idict.GenericParameters[0];
        GenericParameter IDictTValue = idict.GenericParameters[1];
        Debug.Assert(IDictTKey != null);
        Debug.Assert(IDictTValue != null);
        AddKVGetter(ref assembly, ref idict, ref IDictTKey, ref ADictKeyCollection, "Keys");
        AddKVGetter(ref assembly, ref idict, ref IDictTValue, ref IDictValueCollection, "Values");

        var alist = mod.GetType("Rewired.Utils.Classes.Data.AList`1");
        AddBool(ref assembly, ref alist, "IsReadOnly", false);
        AddBool(ref assembly, ref alist, "IsSynchronized", false);

        // var MappedArray = mod.GetType("Rewired.Utils.Classes.Data.MappedArray`1");
        // AddBool(ref assembly, ref MappedArray, "IsSynchronized", false);
        // AddCount(ref assembly, ref MappedArray);

        var CalibrationMap = mod.GetType("Rewired.CalibrationMap");
        GetRidOfCursedMappedArray(ref assembly, ref CalibrationMap);

    }

    private static void PatchAnimancer(ref AssemblyDefinition assembly)
    {

        var mod = assembly.Modules[0];
        var Key = mod.GetType("Animancer.Key");
        TypeDefinition KeyedList = null;
        foreach (TypeDefinition t in Key.NestedTypes) {
            if (t.Name == "KeyedList`1") {
                KeyedList = t;
            }
        }
        Debug.Assert(KeyedList != null);
        AddBool(ref assembly, ref KeyedList, "IsSynchronized", false);
    }

    // Implements stripped methods (e.g. ICollection.IsReadOnly, ICollection.IsSynchronized)
    private static void AddBool(ref AssemblyDefinition assembly, ref TypeDefinition subclass, String name, bool val)
    {
        PropertyDefinition oldBool = null;
        foreach (var p in subclass.Properties) {
            Console.WriteLine($"p: {p.Name} [{p}]");
            if (p.Name.EndsWith($".{name}"))
                oldBool = p;
        }
        subclass.Properties.Remove(oldBool);

        var boolProp = new PropertyDefinition(name, PropertyAttributes.None, assembly.MainModule.TypeSystem.Boolean);
        subclass.Properties.Add(boolProp);

        // Getter
        var method_getter = new MethodDefinition($"get_{name}", MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual | MethodAttributes.Final, assembly.MainModule.TypeSystem.Boolean);
        subclass.Methods.Add(method_getter);
        method_getter.Body = new MethodBody(method_getter);
        boolProp.GetMethod = method_getter;
        var il_return_true = method_getter.Body.GetILProcessor();

        // return true;
        il_return_true.Emit(OpCodes.Ldc_I4, val ? 1 : 0);
        il_return_true.Emit(OpCodes.Ret);
    }

    // Implements stripped getter which looks like
    // private ICollection<TKey> System_002ECollections_002EGeneric_002EIDictionary_003CTKey_002CTValue_003E_002EKeys
    // {
    //     get
    //     {
    //         return null;
    //     }
    // }
    //
    // the original does not `return null` but given that it was stripped, it can't be important... right?
    private static void AddKVGetter(ref AssemblyDefinition assembly, ref TypeDefinition target, ref GenericParameter TKV, ref TypeDefinition Collection, String name)
    {
        PropertyDefinition oldGetter = null;
        foreach (var p in target.Properties) {
            Console.WriteLine($"p: {p.Name} [{p}]");
            if (p.Name.EndsWith($".{name}"))
                oldGetter = p;
        }
        target.Properties.Remove(oldGetter);

        var prop_Keys_13 = new PropertyDefinition(name, PropertyAttributes.None, assembly.MainModule.ImportReference(typeof(System.Collections.Generic.ICollection<>)).MakeGenericInstanceType(TKV));
        target.Properties.Add(prop_Keys_13);

        //Getter
        GenericParameter[] gen = {TKV, TKV};
        var md_get_14 = new MethodDefinition($"get_{name}", MethodAttributes.Private | MethodAttributes.SpecialName | MethodAttributes.HideBySig, Collection.MakeGenericInstanceType(gen));
        target.Methods.Add(md_get_14);
        md_get_14.Body = new MethodBody(md_get_14);
        prop_Keys_13.GetMethod = md_get_14;
        var il_get_15 = md_get_14.Body.GetILProcessor();

        //return null;
        il_get_15.Emit(OpCodes.Ldnull);
        il_get_15.Emit(OpCodes.Ret);
    }

    // This is incomplete and does not work, hence why it is not used.
    //
    // The original is decompiled as:
    // internal sealed class MappedArray<T> : IList<T>, ICollection<T>, IEnumerable<T>, IEnumerable, IList, ICollection
    // ^ notice how it extends both `IX` and `IX<T>`
    // then the decompilation is missing some overrides (as with other classes we are fixing here), but also the overrides it does have are assigned to some of the parent classes, but not all, and even though I'm pretty sure I did them all properly it complains
    // on top of that the subclass is shown in ILSpy as:
    // public struct ASLbldhRhDaqordMaRQMxouLvETB : IEnumerator<\u0001>, IEnumerator, IDisposable
    // what that `\u0001` means, no clue. but it also has the same problems as `MappedArray<T>`
    //
    // ... however since MappedArray<T> is instanciated exactly once in `CalibrationMap()`, it's actually easier to change it to a `List<T>` and call it a day
    // -> that's what we do in GetRidOfCursedMappedArray
    private static void AddCount(ref AssemblyDefinition assembly, ref TypeDefinition target)
    {
        // Remove old ICollection<T>.getCount
        PropertyDefinition oldMethod = null;
        foreach (var p in target.Properties) {
            Console.WriteLine($"p: {p.Name} [{p}]");
            if (p.Name.EndsWith(".ICollection<T>.Count"))
                oldMethod = p;
        }
        target.Properties.Remove(oldMethod);

        var interfacesToRemove = new List<InterfaceImplementation>();
        foreach (var i in target.Interfaces) {
            if (! i.InterfaceType.Name.EndsWith("`1")) {
                interfacesToRemove.Add(i);
            }
        }
        foreach (var i in interfacesToRemove) {
            target.Interfaces.Remove(i);
        }

        var methodsToRemove = new List<MethodDefinition>();
        foreach (var m in target.Methods) {
            if (m.Name.Contains("IList.") || m.Name.Contains("ICollection.") || m.Name.Contains("IEnumerable.")) {
                methodsToRemove.Add(m);
            }
        }
        foreach (var m in methodsToRemove) {
            target.Methods.Remove(m);
        }

        foreach (var m in target.Methods) {
            var overridesToRemove = new List<MethodReference>();
            foreach (var o in m.Overrides) {
                var t = o.DeclaringType.Name;
                if (!t.EndsWith("`1")) {
                    overridesToRemove.Add(o);
                }
            }
            foreach (var o in overridesToRemove) {
                Console.WriteLine($"Removing {o.DeclaringType.Name}.{o.Name} override");
                m.Overrides.Remove(o);
            }
        }

        var prop_Count = new PropertyDefinition("Count", PropertyAttributes.None, assembly.MainModule.TypeSystem.Int32);
        target.Properties.Add(prop_Count);

        TypeReference T = target.GenericParameters[0];

        string systemDllPath = typeof(ICollection).Module.FullyQualifiedName;
        ModuleDefinition systemModule = ModuleDefinition.ReadModule(systemDllPath);
        TypeReference icolGI = assembly.MainModule.ImportReference(typeof(System.Collections.Generic.ICollection<>)).MakeGenericInstanceType(T);
        MethodReference icol_CountRef = null;
        foreach (var m in assembly.MainModule.ImportReference(typeof(System.Collections.Generic.ICollection<>)).Resolve().Methods) {
            if (m.Name == "get_Count" && m.Parameters.Count == 0)
                icol_CountRef = m;
        }
        Debug.Assert(icol_CountRef != null);
        var icol_Count = new MethodReference("get_Count", assembly.MainModule.ImportReference(icol_CountRef).ReturnType) {
             DeclaringType = icolGI,
             HasThis = icol_CountRef.HasThis,
             ExplicitThis = icol_CountRef.ExplicitThis,
             CallingConvention = icol_CountRef.CallingConvention,
        };

        //Getter
        var methodGetCount = new MethodDefinition("get_Count", MethodAttributes.Private | MethodAttributes.SpecialName | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual | MethodAttributes.Final, assembly.MainModule.TypeSystem.Int32);
        target.Methods.Add(methodGetCount);
        methodGetCount.Overrides.Add(icol_Count); //, icolGI.MakeGenericInstanceType(target.GenericParameters[0])));
        methodGetCount.Body = new MethodBody(methodGetCount);
        prop_Count.GetMethod = methodGetCount;
        var il_get_27 = methodGetCount.Body.GetILProcessor();

        FieldReference fld_igvIghfgLUHVtiKQCrkdBLfAExVW_21 = null;
        foreach (var f in target.Fields) {
            if (f.Name == "igvIghfgLUHVtiKQCrkdBLfAExVW") {
                fld_igvIghfgLUHVtiKQCrkdBLfAExVW_21 = f;
                break;
            }
        }
        Debug.Assert(fld_igvIghfgLUHVtiKQCrkdBLfAExVW_21 != null);

        //igvIghfgLUHVtiKQCrkdBLfAExVW.Length
        il_get_27.Emit(OpCodes.Ldarg_0);
        il_get_27.Emit(OpCodes.Ldfld, new FieldReference(fld_igvIghfgLUHVtiKQCrkdBLfAExVW_21.Name, fld_igvIghfgLUHVtiKQCrkdBLfAExVW_21.FieldType, target.MakeGenericInstanceType(target.GenericParameters[0])));
        il_get_27.Emit(OpCodes.Ldlen);
        il_get_27.Emit(OpCodes.Conv_I4);
        il_get_27.Emit(OpCodes.Ret);

    }


    // Replace use of MappedArray<T> by List<T>
    // _As far as I can tell_ (!), there is no functional difference between the two. It's only instanciated once and never updated.
    private static void GetRidOfCursedMappedArray(ref AssemblyDefinition assembly, ref TypeDefinition target)
    {
        /*
         * Step 1: Retrieve the relevant fields and methods from the target class
         */

        // Get both constructors
        MethodDefinition ctor1 = null; // private CalibrationMap()
        MethodDefinition ctor2 = null; // internal CalibrationMap(AxisCalibrationData[] P_0, Func<int, int> P_1)
        foreach (var m in target.Methods) {
            Console.WriteLine($"p: {m.Name}");

            // gets the 2nd one
            if (m.Name == ".ctor" && m.Parameters.Count == 0)
                ctor1 = m;
            else if (m.Name == ".ctor" && m.Parameters.Count == 2)
                ctor2 = m;
        }

        TypeReference cls_AxisCalibration_3 = target.Module.GetType("Rewired.AxisCalibration", false);
        Debug.Assert(cls_AxisCalibration_3 != null);

        TypeReference st_AxisCalibrationData_0 = target.Module.GetType("Rewired.AxisCalibrationData", false);
        Debug.Assert(st_AxisCalibrationData_0 != null);

        // Get fields necessary to redefine the altered methods
        FieldDefinition fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17 = null;
        FieldDefinition fld_vPLRiMzGFBWJqbjiHbvNnaMRdfpCA_16 = null;
        FieldDefinition fld_HxBXTCccJUbZgDqEcbSOzLRVmWE_18 = null;
        foreach (var p in target.Fields) {
            if (p.Name == "RGSCavpsGGeqykbBKKLOwPwAGzYqA")
                fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17 = p;
            if (p.Name == "vPLRiMzGFBWJqbjiHbvNnaMRdfpCA")
                fld_vPLRiMzGFBWJqbjiHbvNnaMRdfpCA_16 = p;
            if (p.Name == "HxBXTCccJUbZgDqEcbSOzLRVmWE")
                fld_HxBXTCccJUbZgDqEcbSOzLRVmWE_18 = p;
        }
        Debug.Assert(fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17 != null);
        Debug.Assert(fld_vPLRiMzGFBWJqbjiHbvNnaMRdfpCA_16 != null);
        Debug.Assert(fld_HxBXTCccJUbZgDqEcbSOzLRVmWE_18 != null);


        // We changed MappedArray<AxisCalibration> to IList<AxisCalibration>
        fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17.FieldType = assembly.MainModule.ImportReference(typeof(System.Collections.Generic.List<>)).MakeGenericInstanceType(cls_AxisCalibration_3);

        // Will be necessary to construct new AxisCalibration
        MethodReference ctor_AxisCalibration_4 = null;
        foreach (var m in cls_AxisCalibration_3.Resolve().Methods) {
            if (m.Name == ".ctor" && m.Parameters.Count == 1)
                ctor_AxisCalibration_4 = m;
        }
        Debug.Assert(ctor_AxisCalibration_4 != null);

        MethodReference lv_open_ctor_38 = null; // new List<AxisCalibration>()
        MethodReference lv_openAddRange_41 = null; // `List.AddRange(IEnumerable)` not in original function BUT necessary to fill the new list with vPLRiMzGFBWJqbjiHbvNnaMRdfpCA
        MethodReference lv_openget_Item_62 = null; // List[int]
        foreach (var m in assembly.MainModule.ImportReference(typeof(System.Collections.Generic.List<>)).Resolve().Methods) {
            if (m.Name == ".ctor" && m.Parameters.Count == 0) {
                lv_open_ctor_38 = m;
            }
            if (m.Name == "AddRange" && m.Parameters.Count == 1) {
                lv_openAddRange_41 = m;
            }
            if (m.Name == "get_Item" && m.Parameters.Count == 1) {
                lv_openget_Item_62 = m;
            }
        }
        Debug.Assert(lv_open_ctor_38 != null);
        Debug.Assert(lv_openAddRange_41 != null);
        Debug.Assert(lv_openget_Item_62 != null);

        MethodReference lv_open_ctor_47 = null; // new ReadOnlyCollection<AxisCalibration>(IEnumerable)
        foreach (var m in assembly.MainModule.ImportReference(typeof(System.Collections.ObjectModel.ReadOnlyCollection<>)).Resolve().Methods) {
            if (m.Name == ".ctor" && m.Parameters.Count == 1) {
                lv_open_ctor_47 = m;
            }
        }
        Debug.Assert(lv_open_ctor_47 != null);

        /*
         * Step 2: Recreate the IL of the constructor (ctor2)
         *
         * IL has been re-generated by running the class through Cecilifier
         * Could I have theoretically done some clever filtering to avoid copy/pasting a bunch of code? Yes.
         * Will I bother? No.
         */

        ctor2.Body.Instructions.Clear(); // ILProcessor.Clear does not exist in BepInEx 5's Cecil version
        var il_ctor_31 = ctor2.Body.GetILProcessor();
        // il_ctor_31.Clear();
        ctor2.Body.Variables.Clear();

        il_ctor_31.Emit(OpCodes.Ldarg_0);

        il_ctor_31.Emit(OpCodes.Call, ctor1);

        //int num = ((P_0 != null) ? P_0.Length : 0);
        var lv_num_34 = new VariableDefinition(assembly.MainModule.TypeSystem.Int32);
        ctor2.Body.Variables.Add(lv_num_34);
        var lbl_conditionEnd_35 = il_ctor_31.Create(OpCodes.Nop);
        var lbl_whenFalse_36 = il_ctor_31.Create(OpCodes.Nop);
        il_ctor_31.Emit(OpCodes.Ldarg_1);
        il_ctor_31.Emit(OpCodes.Ldnull);
        il_ctor_31.Emit(OpCodes.Ceq);
        il_ctor_31.Emit(OpCodes.Ldc_I4_0);
        il_ctor_31.Emit(OpCodes.Ceq);
        il_ctor_31.Emit(OpCodes.Brfalse_S, lbl_whenFalse_36);
        il_ctor_31.Emit(OpCodes.Ldarg_1);
        il_ctor_31.Emit(OpCodes.Ldlen);
        il_ctor_31.Emit(OpCodes.Conv_I4);
        il_ctor_31.Emit(OpCodes.Br_S, lbl_conditionEnd_35);
        il_ctor_31.Append(lbl_whenFalse_36);
        il_ctor_31.Emit(OpCodes.Ldc_I4, 0);
        il_ctor_31.Append(lbl_conditionEnd_35);
        il_ctor_31.Emit(OpCodes.Stloc, lv_num_34);

        //vPLRiMzGFBWJqbjiHbvNnaMRdfpCA = new AxisCalibration[num];
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        il_ctor_31.Emit(OpCodes.Ldloc, lv_num_34);
        il_ctor_31.Emit(OpCodes.Newarr, cls_AxisCalibration_3);
        il_ctor_31.Emit(OpCodes.Stfld, fld_vPLRiMzGFBWJqbjiHbvNnaMRdfpCA_16);

        //RGSCavpsGGeqykbBKKLOwPwAGzYqA = new List<AxisCalibration>();
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        var lv_List_37 = assembly.MainModule.ImportReference(typeof(System.Collections.Generic.List<>)).MakeGenericInstanceType(cls_AxisCalibration_3);
        var mr__ctor_39 = assembly.MainModule.ImportReference(lv_open_ctor_38);
        mr__ctor_39.DeclaringType = lv_List_37;
        il_ctor_31.Emit(OpCodes.Newobj, mr__ctor_39);
        il_ctor_31.Emit(OpCodes.Stfld, fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17);

        //for (int i = 0; i < num; i++)...
        var lv_i_43 = new VariableDefinition(assembly.MainModule.TypeSystem.Int32);
        ctor2.Body.Variables.Add(lv_i_43);
        il_ctor_31.Emit(OpCodes.Ldc_I4, 0);
        il_ctor_31.Emit(OpCodes.Stloc, lv_i_43);
        var lbl_fel_44 = il_ctor_31.Create(OpCodes.Nop);
        var lbl_forCondition_45 = il_ctor_31.Create(OpCodes.Nop);
        il_ctor_31.Append(lbl_forCondition_45);
        //for condition: i < num
        il_ctor_31.Emit(OpCodes.Ldloc, lv_i_43);
        il_ctor_31.Emit(OpCodes.Ldloc, lv_num_34);
        il_ctor_31.Emit(OpCodes.Clt);
        il_ctor_31.Emit(OpCodes.Brfalse, lbl_fel_44);
        //for body

        //vPLRiMzGFBWJqbjiHbvNnaMRdfpCA[i] = new AxisCalibration(P_0[i]);
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        il_ctor_31.Emit(OpCodes.Ldfld, fld_vPLRiMzGFBWJqbjiHbvNnaMRdfpCA_16);
        il_ctor_31.Emit(OpCodes.Ldloc, lv_i_43);
        il_ctor_31.Emit(OpCodes.Ldarg_1);
        il_ctor_31.Emit(OpCodes.Ldloc, lv_i_43);
        il_ctor_31.Emit(OpCodes.Ldelem_Any, st_AxisCalibrationData_0);
        il_ctor_31.Emit(OpCodes.Newobj, ctor_AxisCalibration_4);
        il_ctor_31.Emit(OpCodes.Stelem_Ref);
        //for increment
        il_ctor_31.Emit(OpCodes.Ldloc, lv_i_43);
        il_ctor_31.Emit(OpCodes.Dup);
        il_ctor_31.Emit(OpCodes.Ldc_I4_1);
        il_ctor_31.Emit(OpCodes.Add);
        il_ctor_31.Emit(OpCodes.Stloc, lv_i_43);
        il_ctor_31.Emit(OpCodes.Pop);
        il_ctor_31.Emit(OpCodes.Br, lbl_forCondition_45);
        il_ctor_31.Append(lbl_fel_44);

        //RGSCavpsGGeqykbBKKLOwPwAGzYqA.AddRange(vPLRiMzGFBWJqbjiHbvNnaMRdfpCA);
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        il_ctor_31.Emit(OpCodes.Ldfld, fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17);
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        il_ctor_31.Emit(OpCodes.Ldfld, fld_vPLRiMzGFBWJqbjiHbvNnaMRdfpCA_16);
        var lv_List_40 = assembly.MainModule.ImportReference(typeof(System.Collections.Generic.List<>)).MakeGenericInstanceType(cls_AxisCalibration_3);
        var mr_AddRange_42 = assembly.MainModule.ImportReference(lv_openAddRange_41);
        mr_AddRange_42.DeclaringType = lv_List_40;
        // already in there if we don't define from scratch
        // -> ignore what cecilifier says
        // mr_AddRange_42.Parameters.Add(new ParameterDefinition("collection", lv_openAddRange_41.Parameters[0].Attributes, lv_openAddRange_41.Parameters[0].ParameterType));
        il_ctor_31.Emit(OpCodes.Callvirt, mr_AddRange_42);

        //HxBXTCccJUbZgDqEcbSOzLRVmWE = new ReadOnlyCollection<AxisCalibration>(RGSCavpsGGeqykbBKKLOwPwAGzYqA);
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        var lv_ReadOnlyCollection_46 = assembly.MainModule.ImportReference(typeof(System.Collections.ObjectModel.ReadOnlyCollection<>)).MakeGenericInstanceType(cls_AxisCalibration_3);
        var mr__ctor_48 = assembly.MainModule.ImportReference(lv_open_ctor_47);
        mr__ctor_48.DeclaringType = lv_ReadOnlyCollection_46;
        // mr__ctor_48.Parameters.Add(new ParameterDefinition("list", lv_open_ctor_47.Parameters[0].Attributes, lv_open_ctor_47.Parameters[0].ParameterType));
        il_ctor_31.Emit(OpCodes.Ldarg_0);
        il_ctor_31.Emit(OpCodes.Ldfld, fld_RGSCavpsGGeqykbBKKLOwPwAGzYqA_17);
        il_ctor_31.Emit(OpCodes.Newobj, mr__ctor_48);
        il_ctor_31.Emit(OpCodes.Stfld, fld_HxBXTCccJUbZgDqEcbSOzLRVmWE_18);
        il_ctor_31.Emit(OpCodes.Ret);



        /*
         * Step 3: Update GetAxis()
         * GetAxis() ends with `return RGSCavpsGGeqykbBKKLOwPwAGzYqA[index];`
         * -> change to use correct virtual function
         */
        MethodDefinition GetAxis = null;
        foreach (var m in target.Methods) {
            if (m.Name == "GetAxis" && m.Parameters.Count == 1)
                GetAxis = m;
        }
        Debug.Assert(GetAxis != null);

        var inst24 = GetAxis.Body.Instructions[24];
        var il_GetAxis = GetAxis.Body.GetILProcessor();

        var lv_List_61 = assembly.MainModule.ImportReference(typeof(System.Collections.Generic.List<>)).MakeGenericInstanceType(cls_AxisCalibration_3);
        var mr_get_Item_63 = assembly.MainModule.ImportReference(lv_openget_Item_62);
        mr_get_Item_63.DeclaringType = lv_List_61;

        il_GetAxis.InsertAfter(inst24, il_GetAxis.Create(OpCodes.Callvirt, mr_get_Item_63));
        il_GetAxis.Remove(inst24);
    }
}
