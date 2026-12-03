using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class AssemblyChecks
{
    internal static void Run(string gamePath,string pluginPath)
    {
        int checks=0;
        void Check(bool valid,string message) { checks++; if(!valid)throw new Exception(message); }
        using var game=AssemblyDefinition.ReadAssembly(gamePath);
        using var plugin=AssemblyDefinition.ReadAssembly(pluginPath);
        var patches=plugin.MainModule.GetType("DDEN.LoongNova.ExoPatches");
        Check(patches!=null,"compiled ExoPatches type exists");
        int targets=0;
        foreach(var patch in patches.Methods)
        foreach(var attribute in patch.CustomAttributes.Where(a=>a.AttributeType.FullName=="HarmonyLib.HarmonyPatch"))
        {
            Check(attribute.ConstructorArguments.Count==2,"target declares an explicit type and method: "+patch.Name);
            var type=(TypeReference)attribute.ConstructorArguments[0].Value;
            var name=(string)attribute.ConstructorArguments[1].Value;
            var definition=game.MainModule.GetType(type.FullName);
            Check(definition!=null,"game target type exists: "+type.FullName);
            var candidates=definition.Methods.Where(m=>m.Name==name).ToArray();
            Check(candidates.Length==1,"target is present and unambiguous: "+type.Name+"."+name);
            var target=candidates.Single(); targets++;
            Check(patch.IsStatic,"Harmony patch is static: "+patch.Name);
            foreach(var arg in patch.Parameters)
            {
                var valueType=arg.ParameterType is ByReferenceType reference?reference.ElementType:arg.ParameterType;
                if(arg.Name=="__instance")
                    Check(!target.IsStatic && valueType.FullName==target.DeclaringType.FullName,"instance injection type: "+patch.Name);
                else if(arg.Name=="__result")
                    Check(arg.ParameterType.IsByReference && valueType.FullName==target.ReturnType.FullName,"result injection type: "+patch.Name);
                else
                {
                    var original=target.Parameters.FirstOrDefault(p=>p.Name==arg.Name);
                    Check(original!=null,"named argument injection exists: "+patch.Name+"."+arg.Name);
                    Check(original.ParameterType.FullName==valueType.FullName,"named argument injection matches type: "+patch.Name+"."+arg.Name);
                }
            }
            if(patch.Name is "Encumbrance" or "Movement" or "Force" or "BrokenArmor")
                Check(target.Parameters.Count==0 && target.ReturnType.FullName=="System.Single","body stat targets are parameterless float getters");
            if(patch.Name=="ItemText")
                Check(target.IsStatic && target.Parameters.Count==1 && target.Parameters[0].ParameterType.FullName=="System.String","Item.GetItem(string) target contract");
        }
        Check(targets==10,"all ten declared hooks inspected");
        var armour=patches.Methods.Single(m=>m.Name=="BrokenArmor");
        Check(Calls(armour,"Limb","GetLimbWearables") && Calls(armour,"DDEN.LoongNova.ExoRules","Armor"),"broken armour correction uses native limb coverage and bounded contribution");

        var feature=plugin.MainModule.GetType("DDEN.LoongNova.ExoFeature");
        Check(feature!=null,"compiled independent feature entry exists");
        var initialize=feature.Methods.Single(m=>m.Name=="Initialize");
        Check(Calls(initialize,"DDEN.LoongNova.ExoRegistration","Register"),"feature registers prototype content");
        Check(Calls(initialize,"CUCoreLib.Registries.SaveRegistry","RegisterItemProvider"),"feature registers an item save provider");
        Check(initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Newobj && i.Operand is MethodReference m && m.DeclaringType.FullName=="DDEN.LoongNova.ExoSaveProvider"),"the independent exoskeleton save provider is constructed");
        Check(initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldstr && (string)i.Operand=="com.dden.loongnova.exoskeleton.v1"),"dedicated save identity remains stable");
        Check(Calls(initialize,"HarmonyLib.Harmony","PatchAll") && initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldtoken && i.Operand is TypeReference t && t.FullName==patches.FullName),"feature installs its own patch type");
        Check(Calls(initialize,"DDEN.LoongNova.ExoNetwork","Initialize"),"feature initializes network subsystem");
        var pluginType=plugin.MainModule.GetType("DDEN.LoongNova.LoongNovaPlugin");
        foreach(var pair in new[]{("Awake","Initialize"),("Update","Tick"),("OnDestroy","Stop")})
            Check(Calls(pluginType.Methods.Single(m=>m.Name==pair.Item1),feature.FullName,pair.Item2),"plugin lifecycle connects exoskeleton "+pair.Item2);
        var stop=feature.Methods.Single(m=>m.Name=="Stop");
        Check(Calls(stop,"DDEN.LoongNova.ExoNetwork","Shutdown") && Calls(stop,"HarmonyLib.Harmony","UnpatchSelf"),"shutdown deactivates network and independently unpatches");

        var resources=plugin.MainModule.Resources.OfType<EmbeddedResource>().Where(r=>r.Name.StartsWith("DDEN.LoongNova.nova.PoweredExoskeleton.images.",StringComparison.Ordinal)).ToArray();
        Check(resources.Length==7,"all seven temporary prototype textures are embedded");
        foreach(var file in new[]{"exo-item.png","exo-torso.png","exo-hips.png","exo-upperarm.png","exo-forearm.png","exo-thigh.png","exo-shin.png"})
        {
            var name="DDEN.LoongNova.nova.PoweredExoskeleton.images."+file;
            var resource=resources.SingleOrDefault(r=>r.Name==name);
            Check(resource!=null,"sprite resource matches loader path: "+file);
            var bytes=resource.GetResourceData();
            Check(bytes.Length>24 && bytes.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}),"embedded sprite has PNG header: "+file);
            Check(bytes.Skip(12).Take(4).SequenceEqual(new byte[]{73,72,68,82}),"embedded sprite has image header: "+file);
        }
        Console.WriteLine($"PASS {checks} compiled exoskeleton hook/lifecycle/resource checks against {Path.GetFileName(gamePath)}. Signature checks do not execute Unity or Harmony patches.");
    }
    private static bool Calls(MethodDefinition method,string type,string name) => method.HasBody && method.Body.Instructions.Any(i=>
        i.Operand is MethodReference call && call.DeclaringType.FullName==type && call.Name==name);
}
