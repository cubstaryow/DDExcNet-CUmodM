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
        var visual=plugin.MainModule.GetType("DDEN.LoongNova.ExoVisualFit");
        Check(patches!=null,"compiled ExoPatches type exists");
        Check(visual!=null,"compiled native geometry fitter exists");
        int targets=0; var targetNames=new HashSet<string>(StringComparer.Ordinal);
        foreach(var patch in patches.Methods.Concat(visual.Methods))
        foreach(var attribute in patch.CustomAttributes.Where(a=>a.AttributeType.FullName=="HarmonyLib.HarmonyPatch"))
        {
            Check(attribute.ConstructorArguments.Count==2,"target declares an explicit type and method: "+patch.Name);
            var type=(TypeReference)attribute.ConstructorArguments[0].Value;
            var name=(string)attribute.ConstructorArguments[1].Value;
            var definition=game.MainModule.GetType(type.FullName);
            Check(definition!=null,"game target type exists: "+type.FullName);
            var candidates=definition.Methods.Where(m=>m.Name==name).ToArray();
            Check(candidates.Length==1,"target is present and unambiguous: "+type.Name+"."+name);
            var target=candidates.Single(); targets++; targetNames.Add(type.Name+"."+name);
            Check(patch.IsStatic,"Harmony patch is static: "+patch.Name);
            foreach(var arg in patch.Parameters)
            {
                var valueType=arg.ParameterType is ByReferenceType reference?reference.ElementType:arg.ParameterType;
                if(arg.Name=="__instance")
                    Check(!target.IsStatic && valueType.FullName==target.DeclaringType.FullName,"instance injection type: "+patch.Name);
                else if(arg.Name=="__result")
                    Check(arg.ParameterType.IsByReference && valueType.FullName==target.ReturnType.FullName,"result injection type: "+patch.Name);
                else if(arg.Name=="__state")
                {
                    Check(valueType.FullName=="System.Single","jump cooldown state has consistent float type");
                    Check(arg.IsOut== (patch.Name=="BeforeJump"),"jump prefix owns state and postfix only reads it");
                }
                else if(arg.Name.StartsWith("___",StringComparison.Ordinal))
                {
                    var field=definition.Fields.SingleOrDefault(f=>f.Name==arg.Name.Substring(3));
                    Check(field!=null && field.FieldType.FullName==valueType.FullName,"native field injection matches: "+patch.Name+"."+arg.Name);
                }
                else
                {
                    var original=target.Parameters.FirstOrDefault(p=>p.Name==arg.Name);
                    Check(original!=null,"named argument injection exists: "+patch.Name+"."+arg.Name);
                    Check(original.ParameterType.FullName==valueType.FullName,"named argument injection matches type: "+patch.Name+"."+arg.Name);
                }
            }
            if(patch.Name is "Encumbrance" or "Movement" or "Force" or "BrokenArmor" or "MuscleForce")
                Check(target.Parameters.Count==0 && target.ReturnType.FullName=="System.Single","body stat targets are parameterless float getters");
            if(patch.Name=="ItemText")
                Check(target.IsStatic && target.Parameters.Count==1 && target.Parameters[0].ParameterType.FullName=="System.String","Item.GetItem(string) target contract");
        }
        Check(targets==16 && targetNames.Count==15 && targetNames.Contains("PlayerCamera.TryPerformInventoryAction"),"all sixteen patches and fifteen native targets inspected");
        Check(targetNames.Contains("InventorySlot.get_armPowerMult") && !targetNames.Contains("Limb.get_totalForce"),"muscle assistance runs after native arm power cap without changing muscle condition");
        Check(!targetNames.Contains("Body.get_actualJumpSpeed"),"jump assistance does not alter throwing or fall speed thresholds");
        var stores=patches.Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
            .Where(i=>i.OpCode==OpCodes.Stfld && i.Operand is FieldReference).Select(i=>(FieldReference)i.Operand);
        Check(!stores.Any(f=>new[]{"STR","health","totalForce","maxSpeed","moveForce"}.Contains(f.Name)),"patches do not overwrite permanent character stats");
        var armour=patches.Methods.Single(m=>m.Name=="BrokenArmor");
        Check(Calls(armour,"Limb","GetLimbWearables") && Calls(armour,"DDEN.LoongNova.ExoRules","Armor"),"broken armour correction uses native limb coverage and bounded contribution");

        var feature=plugin.MainModule.GetType("DDEN.LoongNova.ExoFeature");
        Check(feature!=null,"compiled independent feature entry exists");
        var initialize=feature.Methods.Single(m=>m.Name=="Initialize");
        Check(Calls(initialize,"DDEN.LoongNova.ExoRegistration","Register"),"feature registers prototype content");
        Check(Calls(initialize,"DDEN.LoongNova.MultiSlotSaveCompat","RegisterItemProvider") && Calls(plugin.MainModule.GetType("DDEN.LoongNova.MultiSlotSaveCompat").Methods.Single(m=>m.Name=="RegisterItemProvider"),"CUCoreLib.Registries.SaveRegistry","RegisterItemProvider"),"feature registers an item save provider");
        Check(initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Newobj && i.Operand is MethodReference m && m.DeclaringType.FullName=="DDEN.LoongNova.ExoSaveProvider"),"the independent exoskeleton save provider is constructed");
        Check(initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldstr && (string)i.Operand=="com.dden.loongnova.exoskeleton.v1"),"dedicated save identity remains stable");
        Check(Calls(initialize,"HarmonyLib.Harmony","PatchAll") && initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldtoken && i.Operand is TypeReference t && t.FullName==patches.FullName),"feature installs its own patch type");
        Check(Calls(initialize,"DDEN.LoongNova.ExoNetwork","Initialize"),"feature initializes network subsystem");
        Check(Calls(initialize,"DDEN.LoongNova.ExoClawWear","Install"),"feature initializes independent passive claw protection");
        Check(initialize.Body.Instructions.Any(i=>i.OpCode==OpCodes.Ldtoken && i.Operand is TypeReference type && type.FullName==visual.FullName),"feature installs body-fit callbacks");
        var pluginType=plugin.MainModule.GetType("DDEN.LoongNova.LoongNovaPlugin");
        foreach(var pair in new[]{("Awake","Initialize"),("Update","Tick"),("OnDestroy","Stop")})
            Check(Calls(pluginType.Methods.Single(m=>m.Name==pair.Item1),feature.FullName,pair.Item2),"plugin lifecycle connects exoskeleton "+pair.Item2);
        var stop=feature.Methods.Single(m=>m.Name=="Stop");
        Check(Calls(stop,"DDEN.LoongNova.ExoNetwork","Shutdown") && Calls(stop,"HarmonyLib.Harmony","UnpatchSelf"),"shutdown deactivates network and independently unpatches");
        Check(Calls(stop,"DDEN.LoongNova.ExoClawWear","Stop") && Calls(stop,visual.FullName,"Dispose"),"shutdown clears passive claw patches and visual state");
        var fit=visual.Methods.Single(m=>m.Name=="Fit");
        Check(Calls(fit,"UnityEngine.Transform","set_localScale") && !Calls(fit,"UnityEngine.Transform","get_localScale"),"visual fit assigns absolute scale without accumulating previous scale");
        Check(!Calls(fit,"UnityEngine.SpriteRenderer","set_flipX") && !Calls(fit,"UnityEngine.SpriteRenderer","set_flipY"),"body mirror is not duplicated by renderer flip");
        Check(!fit.Body.Instructions.Any(i=>i.Operand is MethodReference call && call.DeclaringType.FullName.Contains("Collider")),"fit leaves collider geometry untouched");
        Check(game.MainModule.GetType("Body").Methods.Where(m=>m.Name=="DropWearable").Any(m=>Calls(m,"UnityEngine.Vector3","get_one") && Calls(m,"UnityEngine.Transform","set_localScale")),"native unequip resets item scale");

        var resources=plugin.MainModule.Resources.OfType<EmbeddedResource>().Where(r=>r.Name.StartsWith("DDEN.LoongNova.nova.PoweredExoskeleton.images.",StringComparison.Ordinal)).ToArray();
        Check(resources.Length==12,"all twelve prototype textures are embedded");
        foreach(var file in new[]{"exo-item.png","exo-torso.png","exo-hips.png","exo-upperarm.png","exo-forearm.png","exo-thigh.png","exo-shin.png","exo-helmet.png","exo-helmet-milky.png","exo-helmet-dune.png","exo-claw.png","exo-boot.png"})
        {
            var name="DDEN.LoongNova.nova.PoweredExoskeleton.images."+file;
            var resource=resources.SingleOrDefault(r=>r.Name==name);
            Check(resource!=null,"sprite resource matches loader path: "+file);
            var bytes=resource.GetResourceData();
            Check(bytes.Length>24 && bytes.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}),"embedded sprite has PNG header: "+file);
            Check(bytes.Skip(12).Take(4).SequenceEqual(new byte[]{73,72,68,82}),"embedded sprite has image header: "+file);
        }
        var registration=plugin.MainModule.GetType("DDEN.LoongNova.ExoRegistration");
        var register=registration.Methods.Single(m=>m.Name=="Register");
        // Audited from the installed resources.assets Experiment prefab. Body.LimbNum names only
        // extremity roots (ArmF/LegF), so that enum cannot be used as a full list of sprite bones.
        var nativeLimbs=new[]{"Head","UpTorso","DownTorso","UpArmF","DownArmF","HandF","UpArmB","DownArmB","HandB",
            "ThighF","CrusF","FootF","ThighB","CrusB","FootB"}.ToHashSet(StringComparer.Ordinal);
        var secondary=new Dictionary<string,string>(StringComparer.Ordinal);
        var instructions=register.Body.Instructions;
        for(int index=0;index<instructions.Count;index++)
        {
            if(instructions[index].Operand is MethodReference add && add.Name=="Add" && index>=2
                && instructions[index-1].Operand is FieldReference helmet && helmet.Name=="_helmet"
                && instructions[index-2].OpCode==OpCodes.Ldstr && (string)instructions[index-2].Operand=="Head")
            {
                Check(!secondary.ContainsKey("Head"),"primary helmet has one native head extension");
                secondary.Add("Head","exo-helmet.png");continue;
            }
            if(!(instructions[index].Operand is MethodReference call) || call.DeclaringType.FullName!=registration.FullName
                || call.Name!="AddLimb" && call.Name!="AddBodyLimb")continue;
            var strings=instructions.Take(index).Where(i=>i.OpCode==OpCodes.Ldstr).Select(i=>(string)i.Operand).TakeLast(2).ToArray();
            Check(strings.Length==2 && nativeLimbs.Contains(strings[0]),"wearable extension uses a real native bone: "+string.Join(",",strings));
            Check(!secondary.ContainsKey(strings[0]),"wearable extension has no duplicate armour contribution: "+strings[0]);
            secondary.Add(strings[0],strings[1]);
        }
        Check(secondary.Count==14 && !secondary.ContainsKey("UpTorso"),"one torso root and fourteen distinct secondary limbs");
        Check(nativeLimbs.SetEquals(secondary.Keys.Append("UpTorso")),"armour covers every limb of the audited Experiment prefab");
        foreach(var part in new[]{("Head","exo-helmet.png"),("HandF","exo-claw.png"),("HandB","exo-claw.png"),("FootF","exo-boot.png"),("FootB","exo-boot.png")})
            Check(secondary.GetValueOrDefault(part.Item1)==part.Item2,"correct full-body artwork mapping: "+part.Item1);
        var nativeFrame=registration.Methods.Single(m=>m.Name=="AddBodyLimb");
        var findBody=registration.Methods.Single(m=>m.Name=="FindBodyReference");
        Check(Calls(nativeFrame,registration.FullName,"FindBodyReference") && Calls(findBody,"Body","LimbByName") && Calls(findBody,"UnityEngine.SpriteRenderer","get_sprite"),"hands and feet use native body sprite geometry");
        var helmets=registration.Methods.Single(m=>m.Name=="HelmetFor");
        var variants=helmets.Body.Instructions.Where(i=>i.OpCode==OpCodes.Ldsfld && i.Operand is FieldReference).Select(i=>((FieldReference)i.Operand).Name);
        Check(variants.ToHashSet().SetEquals(new[]{"_helmet","_helmetMilky","_helmetDune"}) && Calls(fit,registration.FullName,"HelmetFor"),"wearer head selects one of three helmet silhouettes");
        var network=plugin.MainModule.GetType("DDEN.LoongNova.ExoNetwork");
        Check((int)network.Fields.Single(f=>f.Name=="ProtocolVersion").Constant==2,"network capability version is 2");
        foreach(var field in new[]{"ActionChannel","StateChannel"})
            Check(((string)network.Fields.Single(f=>f.Name==field).Constant).EndsWith(".v2",StringComparison.Ordinal),"new capabilities use isolated v2 channel: "+field);
        Console.WriteLine($"PASS {checks} compiled exoskeleton hook/lifecycle/resource checks against {Path.GetFileName(gamePath)}. Signature checks do not execute Unity or Harmony patches.");
    }
    private static bool Calls(MethodDefinition method,string type,string name) => method.HasBody && method.Body.Instructions.Any(i=>
        i.Operand is MethodReference call && call.DeclaringType.FullName==type && call.Name==name);
}
