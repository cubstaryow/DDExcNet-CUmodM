using DDEN.LoongNova;
using CUCoreLib.Helpers;
using Newtonsoft.Json.Linq;
using Mono.Cecil;

internal static class MedicalChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var manufactured=new AmpouleState();
        check(!manufactured.Loaded&&!manufactured.SpawnDoseGranted,"Manufactured injectors must begin empty before any explicit purchase/drop grant");
        var factorySlot=new AmpouleState();
        check(factorySlot.TryGrantSpawnDose()&&factorySlot.Id==MedicalCatalog.MedicalId&&factorySlot.Condition==1&&factorySlot.SpawnDoseGranted,
            "A new injector must receive exactly one full medical ampoule");
        check(!factorySlot.TryGrantSpawnDose(),"Duplicate initialization must not replace or add a dose");
        factorySlot.Consume(out _);var emptyFactorySave=factorySlot.Capture();var emptyFactoryRestored=new AmpouleState();
        check(emptyFactoryRestored.Restore(emptyFactorySave)&&emptyFactoryRestored.SpawnDoseGranted&&!emptyFactoryRestored.TryGrantSpawnDose(),
            "An emptied injector must stay empty after saving instead of receiving another free ampoule");
        var badGrant=emptyFactorySave.DeepClone();badGrant["spawnDoseGranted"]="true";
        check(!emptyFactoryRestored.Restore(badGrant)&&emptyFactoryRestored.Spent,"Malformed one-time spawn markers must preserve the retained empty ampoule atomically");
        var legacyMedical=emptyFactorySave.DeepClone();((JObject)legacyMedical).Remove("spawnDoseGranted");
        check(new AmpouleState().Restore(legacyMedical),"Pre-grant medical saves must remain readable without a refill");
        foreach(string id in new[]{MedicalCatalog.RegenerationId,MedicalCatalog.MedicalId,MedicalCatalog.CirculationId,MedicalCatalog.AwakeningId,MedicalCatalog.ResilienceId})
        {
            check(!CannonAmmoState.IsRound(id)&&!new CannonAmmoState().Load(id,1,false),"Medical ampoules must never enter a cannon magazine");
            var slot=new AmpouleState();check(slot.Load(id,0.75f,true)&&!slot.Load(id,1,false),"A medical injector must hold exactly one ampoule");
            var saved=slot.Capture();var restored=new AmpouleState();
            check(restored.Restore(saved)&&restored.Id==id&&restored.Condition==0.75f&&restored.Favourite,"Ampoule identity/condition/favourite must persist");
            check(restored.Consume(out var used)&&used==id&&restored.Spent&&restored.Loaded&&!restored.Ready&&!restored.Consume(out _),"One injection must consume exactly one dose and retain a non-injectable empty ampoule");
            foreach(string weaponId in Enumerable.Range(0,LootRules.RoundCount).Select(LootRules.BonusRound).Append(Registration.CellId).Append(CannonAmmoState.CarrierId))
                check(!new AmpouleState().Load(weaponId,1,false),"Medical sockets must reject every weapon round, spent case and battery");
            foreach(float bad in new[]{0,-1,1.1f,float.NaN,float.PositiveInfinity})check(!new AmpouleState().Load(id,bad,false),"Invalid ampoule charge/condition must fail without consumption");
            foreach(string key in new[]{"schema","id","condition","favourite","revision"})
            {
                var malformed=(JObject)saved.DeepClone();malformed.Remove(key);string before=slot.Capture().ToString();
                check(!slot.Restore(malformed)&&slot.Capture().ToString()==before,"Incomplete medical saves must fail atomically: "+key);
            }
            var wrong=saved.DeepClone();wrong["id"]=CannonAmmoState.BioId;
            check(!slot.Restore(wrong)&&slot.Id==id,"A weapon ID in an ampoule save must not cross ammunition families");
        }
        foreach(float field in new[]{-99f,-80,0,40,100,180})
        {
            float before=0.5f+field/200;
            float after=0.5f+MedicalRules.RegenerationBlood(field)/200;
            check(Math.Abs(after-before*0.8f)<0.000001,"Regeneration must consume 20 percent of actual volume, including the vanilla offset");
        }
        check(MedicalRules.RegenerationBlood(100)==60,"Normal blood volume must become 80 percent, which is native field value 60");
        var owner=new Body();var stump=new Limb{body=owner,muscleHealth=80,skinHealth=40,distanceToHeart=0};
        var missing=new Limb{body=owner,dismembered=true,distanceToHeart=1};
        var distal=new Limb{body=owner,dismembered=true,distanceToHeart=2};
        var unrelated=new Limb{body=owner,dismembered=true,distanceToHeart=1};
        stump.connectedLimbs=new[]{missing};missing.connectedLimbs=new[]{stump,distal};distal.connectedLimbs=new[]{missing};
        missing.GetStatus<MedicalTreatment>().Remaining=2;
        owner.limbs=new[]{stump,missing,distal,unrelated};
        check(MedicalEffects.CanInject(stump,MedicalCatalog.RegenerationId),"A valid stump must recognize its adjacent missing branch");
        DDEN.Shared.Mp.IsRunning=false;
        MedicalEffects.Apply(stump,MedicalCatalog.RegenerationId);
        check(missing.dismembered&&distal.dismembered&&stump.GetStatus<LimbGrowth>().Remaining==45,
            "Regeneration must start a saved 45-second growth timer without immediately restoring limbs");
        UnityEngine.Time.deltaTime=44;LimbGrowthPatch.Grow(owner);
        check(missing.dismembered&&distal.dismembered&&stump.GetStatus<LimbGrowth>().Remaining==1,"Growth must wait for the entire countdown");
        UnityEngine.Time.deltaTime=1;LimbGrowthPatch.Grow(owner);
        check(!missing.dismembered&&!distal.dismembered&&unrelated.dismembered&&missing.Reattachments==0,
            "Delayed growth must restore only planned segments without using whole-extremity reattachment");
        check(missing.muscleHealth==10&&missing.skinHealth==10&&distal.muscleHealth==10&&distal.skinHealth==10,"Every newly restored segment must finish at ten percent health");
        check(missing.GetStatus<MedicalTreatment>().Remaining==0,"Newly grown limbs must not inherit a stale local treatment from the amputated limb");
        check(stump.muscleHealth==20&&stump.skinHealth==10&&owner.bloodVolume==60&&owner.consciousness==0&&owner.Ragdolls==1,
            "Regeneration must quarter both stump health values, consume actual blood and begin unconsciousness");
        check(!MedicalEffects.CanInject(stump,MedicalCatalog.RegenerationId),"A restored branch must not allow wasting another regeneration dose");
        owner.consciousness=70;UnityEngine.Time.deltaTime=59;RegenerationComaPatch.Hold(owner);
        check(owner.GetStatus<RegenerationComa>().Remaining==1&&owner.consciousness==0,"The regeneration coma must continuously hold for the full minute");
        UnityEngine.Time.deltaTime=1;RegenerationComaPatch.Hold(owner);owner.consciousness=3;RegenerationComaPatch.Hold(owner);
        check(owner.GetStatus<RegenerationComa>().Remaining==0&&owner.consciousness==3,"Expiration must stop holding consciousness without forcing recovery or healing");
        foreach(float frame in new[]{0.02f,0.1f,1f,5f})
        {
            var body=new Body{bloodVolume=37};
            var local=new Limb{body=body,muscleHealth=5,skinHealth=10,infectionAmount=100,infected=true,bleedAmount=100,pain=100,broken=true,boneHealTimer=100};
            var distant=new Limb{body=body,muscleHealth=20,skinHealth=25,infectionAmount=90,infected=true,pain=80,broken=true,boneHealTimer=100};
            var partial=new Limb{body=body,muscleHealth=20,skinHealth=25,broken=true,boneHealTimer=25};
            var prosthetic=new Limb{body=body,muscleHealth=20,skinHealth=30,broken=true,boneHealTimer=100,prostheticInfo=new Limb.ProstheticInfo{hasProsthetic=true}};
            var severed=new Limb{body=body,dismembered=true,muscleHealth=0,skinHealth=0};body.limbs=new[]{local,distant,partial,prosthetic,severed};
            MedicalEffects.Apply(local,MedicalCatalog.MedicalId);
            check(local.muscleHealth==5&&local.disinfectionTime==600&&body.bloodVolume==37&&local.broken&&local.boneHealTimer==100,"Medical doses must start local treatment and disinfection without an instant heal, fracture mend or blood refill");
            float elapsed=0;while(elapsed<3){float step=Math.Min(frame,3-elapsed);UnityEngine.Time.deltaTime=step;MedicalTreatmentPatch.Treat(local);DragonLifeBlessingPatch.Bless(body);elapsed+=step;}
            check(Math.Abs(local.muscleHealth-65)<0.002&&Math.Abs(local.skinHealth-70)<0.002&&local.infectionAmount<0.002&&local.bleedAmount<10.002&&local.pain<0.002,
                "The three-second burst must restore sixty limb-health points and strongly reduce infection, bleeding and pain at any frame rate");
            check(distant.muscleHealth==20&&body.GetStatus<DragonLifeBlessing>().Remaining>119.99
                &&Math.Abs(local.GetStatus<MedicalTreatment>().Remaining-7)<0.002,
                "Rapid treatment must continue beyond three seconds and defer its aftereffect for ten seconds");
            while(elapsed<10){float step=Math.Min(frame,10-elapsed);UnityEngine.Time.deltaTime=step;MedicalTreatmentPatch.Treat(local);DragonLifeBlessingPatch.Bless(body);elapsed+=step;}
            check(local.muscleHealth==100&&local.skinHealth==100&&local.bleedAmount<0.002&&local.GetStatus<MedicalTreatment>().Remaining<0.002
                &&local.broken&&Math.Abs(local.boneHealTimer-80)<0.01&&distant.boneHealTimer==100,
                "Ten seconds of rapid treatment must finish at capped limb health, complete hemostasis, and heal 20% of the injected fracture");
            check(Math.Abs(distant.muscleHealth-20)<0.002&&body.GetStatus<DragonLifeBlessing>().Remaining>119.99,
                "The full 120-second aftereffect must begin only after the ten-second local treatment");
            elapsed=0;while(elapsed<120){float step=Math.Min(frame,120-elapsed);UnityEngine.Time.deltaTime=step;DragonLifeBlessingPatch.Bless(body);elapsed+=step;}
            check(Math.Abs(distant.muscleHealth-80)<0.02&&Math.Abs(distant.skinHealth-85)<0.02&&Math.Abs(distant.infectionAmount-30)<0.02&&distant.pain<0.001,
                "Dragon Life Blessing must heal all present organic limbs at 0.5/s and provide analgesia for 120 seconds");
            check(local.broken&&Math.Abs(local.boneHealTimer-50)<0.05&&distant.broken&&Math.Abs(distant.boneHealTimer-70)<0.05
                &&!partial.broken&&partial.boneHealTimer==0&&partial.BoneRepairs==1&&prosthetic.broken&&prosthetic.boneHealTimer==100,
                "Full medical ampoule course heals half of a fresh fracture on the injected limb, 30% body-wide, mends partial fractures, and skips prostheses");
            check(local.muscleHealth==100&&local.skinHealth==100&&prosthetic.muscleHealth==20&&severed.muscleHealth==0&&body.bloodVolume==100,
                "Healing caps limb health, skips prostheses/missing limbs, and finishes rapid circulation recovery at normal volume");
            float ended=distant.muscleHealth;UnityEngine.Time.deltaTime=5;DragonLifeBlessingPatch.Bless(body);
            check(Math.Abs(distant.muscleHealth-ended)<0.02,"Blessing must expire without an extra tick beyond its duration");
        }
        foreach(float volume in new[]{-90f,37f,100f,180f})
        foreach(float pressure in new[]{20f,120f,220f})
        foreach(float frame in new[]{0.02f,1f,5f})
        {
            DDEN.Shared.Mp.IsRunning=false;
            var circulation=new Body{bloodVolume=volume,bloodPressure=pressure};
            var site=new Limb{body=circulation};circulation.limbs=new[]{site};
            MedicalEffects.Apply(site,MedicalCatalog.MedicalId);
            float elapsed=0;while(elapsed<10){float step=Math.Min(frame,10-elapsed);UnityEngine.Time.deltaTime=step;DragonLifeBlessingPatch.Bless(circulation);elapsed+=step;}
            check(circulation.bloodVolume==100&&circulation.bloodPressure==120,
                "Rapid treatment normalizes low/high circulation without overshoot at every frame rate");
            circulation.bloodVolume=37;circulation.bloodPressure=40;
            UnityEngine.Time.deltaTime=5;DragonLifeBlessingPatch.Bless(circulation);
            check(Math.Abs(circulation.bloodVolume-37)<0.002&&Math.Abs(circulation.bloodPressure-40)<0.002,
                "Aftereffect must not refill blood or correct pressure after rapid treatment expires");
            DDEN.Shared.Mp.IsRunning=true;DDEN.Shared.Mp.IsServer=false;
            MedicalEffects.RecoverCirculation(circulation,10);
            check(Math.Abs(circulation.bloodVolume-37)<0.002&&Math.Abs(circulation.bloodPressure-40)<0.002,
                "A multiplayer client cannot apply circulation recovery independently");
        }
        var clientBody=new Body{NetworkBody=new OfflineNetBody(),bloodVolume=50};
        var clientLimb=new Limb{body=clientBody,muscleHealth=10,skinHealth=10,infectionAmount=90,pain=50,broken=true,boneHealTimer=100};clientBody.limbs=new[]{clientLimb};
        DDEN.Shared.Mp.IsRunning=true;DDEN.Shared.Mp.IsServer=false;bool rejected=false;
        try{MedicalEffects.Apply(clientLimb,MedicalCatalog.MedicalId);}catch(InvalidOperationException){rejected=true;}
        check(rejected&&clientBody.bloodVolume==50&&clientLimb.muscleHealth==10,"Clients must never apply or spend a second medical dose locally");
        clientLimb.GetStatus<MedicalTreatment>().Remaining=3;clientBody.GetStatus<DragonLifeBlessing>().Remaining=120;
        UnityEngine.Time.deltaTime=1;MedicalTreatmentPatch.Treat(clientLimb);DragonLifeBlessingPatch.Bless(clientBody);
        check(clientLimb.muscleHealth==10&&clientLimb.infectionAmount==90&&clientLimb.pain==50&&clientLimb.broken&&clientLimb.boneHealTimer==100,"Client BUFF countdowns must leave health and fracture state to the native authoritative packet");
        DDEN.Shared.Mp.IsServer=true;MedicalEffects.Apply(clientLimb,MedicalCatalog.MedicalId);
        check(OfflineMedicalSync.Pushes==1,"Host medical actions must force a reliable original health snapshot");
        DDEN.Shared.Mp.IsRunning=false;DDEN.Shared.Mp.IsServer=false;
        foreach(var snapshot in new[]{JObject.FromObject(new RegenerationComa{Remaining=42}),JObject.FromObject(new DragonLifeBlessing{Delay=1,Remaining=111})})
            check(snapshot.Value<float>("Remaining")>0,"Persistent CCL statuses must expose their remaining duration in serializable data");
        var tool=new Item{id=MedicalCatalog.InjectorId};var vial=new Item{id=MedicalCatalog.MedicalId};
        var button=new InvButton{Item=tool};var hit=new UnityEngine.EventSystems.RaycastResult{gameObject=new UnityEngine.EventSystems.FakeHit{Button=button}};
        var hits=new List<UnityEngine.EventSystems.RaycastResult>{hit};var camera=new PlayerCamera{body=new Body(),dragItem=vial};bool result=false;
        check(!BeltInteractionPatches.InventoryAction(camera,hit,hits,ref result)&&result&&MedicalInjector.For(tool).RequestedAmpoule==vial,
            "Ground/container ampoule dragging must use the same early inventory loading path as existing equipment");
        camera.dragItem=new Item{id=CannonAmmoState.BioId};int requests=MedicalInjector.For(tool).Requests;
        check(BeltInteractionPatches.InventoryAction(camera,hit,hits,ref result)&&MedicalInjector.For(tool).Requests==requests,"Weapon rounds must never dispatch an injector load");
        var crateMedical=ArsenalLootPool.Entries(2,"medical").Select(e=>e.Id).ToHashSet();
        check(crateMedical.Contains(MedicalCatalog.InjectorId)&&crateMedical.Contains(MedicalCatalog.RegenerationId)
            &&crateMedical.Contains(MedicalCatalog.MedicalId)&&!ArsenalLootPool.Entries(2,"ammo").Any(),
            "Medical equipment must enter medical-crate slots without adding weapon ammo to those crates");
        foreach(string id in new[]{"grabbershroom","mushroomdropper","bouncecap","fungalibungali","mushroomplatform","sidestabber","sidestabberflip","skullcrusher","jumppad","soundcannon","coil","piston","pistonleft","pistonright","turret","ceilingturret","sawblade","landmine"})
            check(BreachTargets.IsTarget("BuildingEntity",id,true),"Explicit stationary traps must be included even if generic/organic: "+id);
        foreach(string type in new[]{"GrabberPlant","BounceShroom","SoundCannon","JumpPadScript","PistonScript","BarbedFence","SpikeStabberScript","BearTrap","SawbladeScript"})
            check(BreachTargets.IsTarget(type,null,false),"Native trap behavior must be included: "+type);
        foreach(string type in new[]{"GrabberPlant","BounceShroom","SpikeStabberScript"})
            check(BreachTargets.IsTarget(type,null,true),"Organic trap components must remain removable even without an explicit prefab ID: "+type);
        foreach(string id in new[]{"thornbackelder","shadecrawler","laserdrone","caveticks","overgrowntick","guard","trader"})
            check(!BreachTargets.IsTarget("BuildingEntity",id,true),"Extending stationary hazards must not include roaming creatures or NPCs: "+id);
        check(AmpouleFluidCatalog.All.Length==5 && AmpouleFluidCatalog.CraftIntelligence==14 && AmpouleFluidCatalog.CraftDragonization==50f && AmpouleFluidCatalog.InjectSecondsPerMl==6f
            && AmpouleFluidCatalog.All.Single(s=>s.AmpouleId==MedicalCatalog.MedicalId).VolumeMl==200f
            && AmpouleFluidCatalog.All.Single(s=>s.AmpouleId==MedicalCatalog.CirculationId).VolumeMl==200f
            && AmpouleFluidCatalog.All.Single(s=>s.AmpouleId==MedicalCatalog.RegenerationId).VolumeMl==500f
            && AmpouleFluidCatalog.All.Single(s=>s.AmpouleId==MedicalCatalog.AwakeningId).VolumeMl==100f
            && AmpouleFluidCatalog.All.Single(s=>s.AmpouleId==MedicalCatalog.ResilienceId).VolumeMl==500f,
            "All five ampoule fluids match their exact crafting volumes, INT 14, 50 dragonization and 6s/mL injection rate");
        foreach(float frame in new[]{0.02f,1f,5f})
        {
            var plasmaBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f};
            var orgA=new Limb{body=plasmaBody,muscleHealth=100,skinHealth=100};
            var orgB=new Limb{body=plasmaBody,muscleHealth=100,skinHealth=100};
            var prosth=new Limb{body=plasmaBody,muscleHealth=100,skinHealth=100,prostheticInfo=new Limb.ProstheticInfo{hasProsthetic=true}};
            var sev=new Limb{body=plasmaBody,dismembered=true,muscleHealth=100,skinHealth=100};
            plasmaBody.limbs=new[]{orgA,orgB,prosth,sev};
            RawDragonPlasmaEffects.ApplyDrink(100,plasmaBody);
            check(plasmaBody.vomiter.Vomits==1 && plasmaBody.GetStatus<RawDragonPlasmaAftereffect>().Remaining==30f,
                "Drinking raw plasma causes immediate vomiting and 30s aftereffect");
            float elapsed=0;while(elapsed<30){float step=Math.Min(frame,30-elapsed);RawDragonPlasmaEffects.Tick(plasmaBody,step,_=>0);elapsed+=step;}
            float totalLoss=(100-orgA.muscleHealth)+(100-orgB.muscleHealth);
            check(plasmaBody.alive && Math.Abs(plasmaBody.thirst-47f)<0.01 && Math.Abs(plasmaBody.hunger-47f)<0.01 && Math.Abs(plasmaBody.happiness-47f)<0.01
                && Math.Abs(totalLoss-30f)<0.02 && Math.Abs((100-orgA.skinHealth)+(100-orgB.skinHealth)-30f)<0.02
                && Math.Abs(plasmaBody.internalBleeding-12f)<0.02 && Math.Abs(plasmaBody.bloodVolume-98.5f)<0.02 && Math.Abs(plasmaBody.temperature-38.5f)<0.02
                && prosth.muscleHealth==100 && sev.muscleHealth==100,
                "30s drink aftereffect drains 3 thirst/hunger/mood, 1.5 blood, +1.5C temp, +12 internal bleeding and 30 limb health without fatal collapse");
        }
        {
            var injBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            var limbA=new Limb{body=injBody,muscleHealth=100,skinHealth=100};
            var limbB=new Limb{body=injBody,muscleHealth=100,skinHealth=100};
            injBody.limbs=new[]{limbA,limbB};
            UnityEngine.Random.NextFloat=10f;
            RawDragonPlasmaEffects.ApplyInject(1,limbA);
            var st=injBody.GetStatus<RawDragonPlasmaAftereffect>();
            check(injBody.vomiter.Vomits==0 && st.Remaining==0f && st.PendingRemaining==6f && st.PendingDelay==10f,
                "Injecting 1mL schedules 6s aftereffect after a 10-20s delay without vomiting");
            RawDragonPlasmaEffects.Tick(injBody,9f,_=>0);
            check(st.Remaining==0f && st.PendingDelay==1f && injBody.thirst==50f && limbA.muscleHealth==100f,
                "No debuff or vital drain occurs before the 10-20s delay elapses");
            RawDragonPlasmaEffects.Tick(injBody,1f,_=>0);
            check(st.Remaining==6f && st.PendingRemaining==0f && st.PendingDelay==0f,
                "1mL injection activates its 6s aftereffect once the delay finishes");
            RawDragonPlasmaEffects.Tick(injBody,6f,_=>0);
            check(injBody.alive && injBody.brainHealth==100f && !injBody.triedRollingLastStand,
                "Minimal 1mL injection is non-lethal, spares brain integrity and never locks out last stand");
            var bigBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            bigBody.limbs=new[]{new Limb{body=bigBody,muscleHealth=100,skinHealth=100}};
            var bigSt=bigBody.GetStatus<RawDragonPlasmaAftereffect>();
            UnityEngine.Random.NextFloat=20f;
            RawDragonPlasmaEffects.ApplyInject(100,bigBody.limbs[0]);
            check(bigBody.vomiter.Vomits==0 && bigSt.Remaining==0f && bigSt.PendingRemaining==600f && bigSt.PendingDelay==20f,
                "Injecting 100mL queues 600s aftereffect at 6s/mL with max 20s delay");
            RawDragonPlasmaEffects.Tick(bigBody,20f,_=>0);
            check(bigSt.Remaining==600f && bigSt.PendingRemaining==0f,"100mL injection grants full 600s aftereffect");
            RawDragonPlasmaEffects.ApplyDrink(100,bigBody);
            check(bigBody.vomiter.Vomits==1 && bigSt.Remaining==600f,"Drinking raw plasma triggers vomit without shortening a longer active injection debuff");
            var multiBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            var multiA=new Limb{body=multiBody,muscleHealth=100,skinHealth=100};
            var multiB=new Limb{body=multiBody,muscleHealth=100,skinHealth=100};
            multiBody.limbs=new[]{multiA,multiB};
            UnityEngine.Random.NextFloat=12f;
            RawDragonPlasmaEffects.ApplyInject(10,multiA);
            RawDragonPlasmaEffects.Tick(multiBody,8f,_=>0);
            UnityEngine.Random.NextFloat=14f;
            RawDragonPlasmaEffects.ApplyInject(15,multiB);
            var multiSt=multiBody.GetStatus<RawDragonPlasmaAftereffect>();
            check(multiBody.vomiter.Vomits==0 && multiSt.PendingRemaining==150f && multiSt.PendingDelay==14f && multiSt.Remaining==0f,
                "A second injection accumulates 6s/mL and resets the delay to 10-20s after the last injection");
            MedicalEffects.Apply(multiA,MedicalCatalog.MedicalId);
            check(multiSt.PendingRemaining==30f && multiSt.PendingDelay==14f,"One medical ampoule purges 120s from pending raw plasma duration");
            MedicalEffects.Apply(multiA,MedicalCatalog.MedicalId);
            check(multiSt.PendingRemaining==0f && multiSt.PendingDelay==0f,"Purging all pending raw plasma clears its delay");
            var midBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            var midA=new Limb{body=midBody,muscleHealth=100,skinHealth=100};
            var midB=new Limb{body=midBody,muscleHealth=100,skinHealth=100};
            midBody.limbs=new[]{midA,midB};
            UnityEngine.Random.NextFloat=15f;
            RawDragonPlasmaEffects.ApplyInject(20,midA);
            RawDragonPlasmaEffects.Tick(midBody,15f,_=>0);
            check(midBody.vomiter.Vomits==0 && midBody.GetStatus<RawDragonPlasmaAftereffect>().Remaining==120f,"Injecting 20mL activates 120s aftereffect after 15s delay without vomiting");
            for(int t=0;t<120;t++) RawDragonPlasmaEffects.Tick(midBody,1f,_=>0);
            check(midBody.alive && midBody.brainHealth==100f && !midBody.triedRollingLastStand
                && Math.Abs(midBody.internalBleeding-48f)<0.05 && Math.Abs(midBody.temperature-43f)<0.05
                && Math.Abs(midBody.bloodVolume-94f)<0.05 && midBody.fibrillationProgress>52f && midBody.septicShock>52f,
                "20mL injection is critically dangerous without direct brain loss, forced death or last-stand lock");
            var midPlusBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            midPlusBody.limbs=new[]{new Limb{body=midPlusBody,muscleHealth=100,skinHealth=100}};
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(30,midPlusBody.limbs[0]);
            RawDragonPlasmaEffects.Tick(midPlusBody,10f,_=>0);
            for(int t=0;t<180;t++) RawDragonPlasmaEffects.Tick(midPlusBody,1f,_=>0);
            check(midPlusBody.alive && midPlusBody.brainHealth==100f && !midPlusBody.triedRollingLastStand
                && midPlusBody.fibrillationProgress>95f && midPlusBody.septicShock>95f,
                "30mL (180s) leaves 60s remaining at 120s so brain integrity stays untouched while critical vitals still escalate");
            var threshBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            threshBody.limbs=new[]{new Limb{body=threshBody,muscleHealth=100,skinHealth=100}};
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(35,threshBody.limbs[0]);
            RawDragonPlasmaEffects.Tick(threshBody,10f,_=>0);
            for(int t=0;t<120;t++) RawDragonPlasmaEffects.Tick(threshBody,1f,_=>0);
            check(threshBody.brainHealth==100f,"35mL (210s) causes zero brain loss during the first 120s");
            for(int t=0;t<30;t++) RawDragonPlasmaEffects.Tick(threshBody,1f,_=>0);
            float brainAfter150=threshBody.brainHealth;
            check(Math.Abs(brainAfter150-64f)<0.1f,"Brain integrity decays only while elapsed > 120s and remaining > 60s (120s..150s)");
            for(int t=0;t<60;t++) RawDragonPlasmaEffects.Tick(threshBody,1f,_=>0);
            check(Math.Abs(threshBody.brainHealth-brainAfter150)<0.001f,"Brain decay stops immediately once remaining drops to <= 60s");
            var highBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            highBody.limbs=new[]{new Limb{body=highBody,muscleHealth=100,skinHealth=100}};
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(50,highBody.limbs[0]);
            RawDragonPlasmaEffects.Tick(highBody,10f,_=>0);
            for(int t=0;t<250;t++) RawDragonPlasmaEffects.Tick(highBody,1f,_=>0);
            check(!highBody.alive && highBody.brainHealth==0f && !highBody.triedRollingLastStand
                && highBody.fibrillationProgress>95f && highBody.septicShock>95f,
                "Higher doses (>60s remaining after 120s) naturally escalate to fatal collapse without locking last stand");
            var purgeBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            purgeBody.limbs=new[]{new Limb{body=purgeBody,muscleHealth=100,skinHealth=100}};
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(50,purgeBody.limbs[0]);
            RawDragonPlasmaEffects.Tick(purgeBody,10f,_=>0);
            var purgeSt=purgeBody.GetStatus<RawDragonPlasmaAftereffect>();
            MedicalEffects.Apply(purgeBody.limbs[0],MedicalCatalog.MedicalId);
            check(purgeSt.Remaining==180f,"One medical ampoule removes 120s from an active raw plasma debuff");
            MedicalEffects.Apply(purgeBody.limbs[0],MedicalCatalog.MedicalId);MedicalEffects.Apply(purgeBody.limbs[0],MedicalCatalog.MedicalId);
            check(purgeSt.Remaining==0f && purgeSt.ActiveElapsed==0f && !purgeSt.Injected,"Repeated medical ampoules completely clear the active raw plasma debuff");
            check(RawDragonPlasmaRules.Severity(600,0)==0 && !RawDragonPlasmaRules.IsCritical(600,0)
                && RawDragonPlasmaRules.Severity(600,5)==1 && !RawDragonPlasmaRules.IsCritical(600,5)
                && RawDragonPlasmaRules.Severity(600,10)==2 && !RawDragonPlasmaRules.IsCritical(600,10)
                && RawDragonPlasmaRules.Severity(600,15)==3 && RawDragonPlasmaRules.IsCritical(600,15),
                "Raw plasma severity ramps gradually over 15s up to critical intensity");
            check(RawDragonPlasmaRules.Severity(120,30)==3 && RawDragonPlasmaRules.IsCritical(120,30)
                && RawDragonPlasmaRules.Severity(100,30)==2 && !RawDragonPlasmaRules.IsCritical(100,30)
                && RawDragonPlasmaRules.Severity(50,30)==1 && RawDragonPlasmaRules.Severity(20,30)==0
                && RawDragonPlasmaRules.Severity(30,5)==1 && RawDragonPlasmaRules.Severity(30,30)==1 && !RawDragonPlasmaRules.IsCritical(30,30),
                "Raw plasma severity scales with remaining time and drink durations stay non-critical");
            var rampBody=new Body{thirst=50,hunger=50,happiness=50};rampBody.limbs=new[]{new Limb{body=rampBody}};
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(25,rampBody.limbs[0]);
            var rampSt=rampBody.GetStatus<RawDragonPlasmaAftereffect>();
            RawDragonPlasmaEffects.Tick(rampBody,10f,_=>0);
            check(rampSt.ActiveElapsed==0f && rampSt.Remaining==150f && !RawDragonPlasmaRules.IsCritical(rampSt.Remaining,rampSt.ActiveElapsed),
                "ActiveElapsed stays zero during delay and starts non-critical on activation");
            RawDragonPlasmaEffects.Tick(rampBody,15f,_=>0);
            check(rampSt.ActiveElapsed==15f && RawDragonPlasmaRules.IsCritical(rampSt.Remaining,rampSt.ActiveElapsed),
                "ActiveElapsed ramps up to critical after 15s active");
            RawDragonPlasmaEffects.Tick(rampBody,135f,_=>0);
            check(rampSt.Remaining==0f && rampSt.ActiveElapsed==0f,"ActiveElapsed resets to zero when the debuff expires");
            // Drinking during a pending injection starts 30s immediately, and pending adds on top when its delay expires.
            var mixBody=new Body{thirst=50,hunger=50,happiness=50};mixBody.limbs=new[]{new Limb{body=mixBody}};
            UnityEngine.Random.NextFloat=10f;
            RawDragonPlasmaEffects.ApplyInject(5,mixBody.limbs[0]);
            RawDragonPlasmaEffects.ApplyDrink(50,mixBody);
            var mixSt=mixBody.GetStatus<RawDragonPlasmaAftereffect>();
            check(mixBody.vomiter.Vomits==1 && mixSt.Remaining==30f && mixSt.PendingRemaining==30f && mixSt.PendingDelay==10f,
                "Drinking starts 30s immediately without cancelling a pending injection");
            RawDragonPlasmaEffects.Tick(mixBody,10f,_=>0);
            check(Math.Abs(mixSt.Remaining-50f)<0.01 && mixSt.PendingRemaining==0f,"Pending injection adds cleanly onto active drink debuff");
            mixBody.alive=false;RawDragonPlasmaEffects.ApplyInject(10,mixBody.limbs[0]);
            mixSt.PendingRemaining=60f;mixSt.PendingDelay=10f;mixSt.ActiveElapsed=12f;RawDragonPlasmaEffects.Tick(mixBody,1f,_=>0);
            check(mixSt.Remaining==0f && mixSt.PendingRemaining==0f && mixSt.PendingDelay==0f && mixSt.ActiveElapsed==0f,"Death clears both active and pending raw plasma state");
            // Rule 2: ???? round direct hit clears immediately; healing field drains at -10s/s.
            var revTarget=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            revTarget.limbs=new[]{new Limb{body=revTarget}};
            var revSt=revTarget.GetStatus<RawDragonPlasmaAftereffect>();
            revSt.Remaining=120f;revSt.PendingRemaining=60f;revSt.PendingDelay=10f;revSt.ActiveElapsed=30f;revSt.Injected=true;revSt.PendingInjected=true;
            var prevCam=PlayerCamera.main;
            PlayerCamera.main=new PlayerCamera{body=revTarget};
            HealingFieldEffects.Apply(revTarget,2.5f);
            check(Math.Abs(revSt.Remaining-95f)<0.01f && revSt.PendingRemaining==60f,"Healing field drains raw dragon plasma at 10s per second");
            var shooter=new Body();
            var revCol=new UnityEngine.Collider2D{gameObject=new UnityEngine.GameObject{Body=revTarget}};
            UnityEngine.Physics2D.Hits=new[]{new UnityEngine.RaycastHit2D{collider=revCol,distance=5,point=new UnityEngine.Vector2(5,0)}};
            CannonRevival.Fire(shooter,new UnityEngine.Vector2(0,0),new UnityEngine.Vector2(1,0),CannonAmmoState.Profile(CannonAmmoState.RevivalId));
            check(revSt.Remaining==0f && revSt.PendingRemaining==0f && revSt.ActiveElapsed==0f && !revSt.Injected && !revSt.PendingInjected,
                "Direct ???? round hit on a living player immediately clears active and pending raw dragon plasma");
            UnityEngine.Physics2D.Hits=Array.Empty<UnityEngine.RaycastHit2D>();HealingFields.State.Active.Clear();PlayerCamera.main=prevCam;
            // Rule 3: Last Stand clears active and pending raw plasma only when the roll succeeds.
            var lsBody=new Body();var lsSt=lsBody.GetStatus<RawDragonPlasmaAftereffect>();
            lsSt.Remaining=90f;lsSt.PendingRemaining=45f;lsSt.PendingDelay=12f;lsSt.ActiveElapsed=20f;lsSt.Injected=true;lsSt.PendingInjected=true;
            RawDragonPlasmaLastStandPatch.Before(lsBody,out bool lsState);
            RawDragonPlasmaLastStandPatch.After(lsBody,lsState);
            check(lsSt.Remaining==90f && lsSt.PendingRemaining==45f,"Failed Last Stand roll does not clear raw dragon plasma");
            RawDragonPlasmaLastStandPatch.Before(lsBody,out lsState);
            lsBody.succesfullyRolledLastStand=true;
            RawDragonPlasmaLastStandPatch.After(lsBody,lsState);
            check(lsSt.Remaining==0f && lsSt.PendingRemaining==0f && lsSt.ActiveElapsed==0f && !lsSt.Injected && !lsSt.PendingInjected,
                "Successful Last Stand immediately clears active and pending raw dragon plasma");
            lsSt.Remaining=30f;
            RawDragonPlasmaLastStandPatch.Before(lsBody,out lsState);
            RawDragonPlasmaLastStandPatch.After(lsBody,lsState);
            check(lsSt.Remaining==30f,"Subsequent TryLastStand calls after already rolling Last Stand do not auto-clear new doses");
            // Rule 4: Neural Resilience prevents brain integrity decay without consuming its charge.
            var resBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            resBody.limbs=new[]{new Limb{body=resBody,muscleHealth=100,skinHealth=100}};
            resBody.GetStatus<NeuralResilience>().Charges=1;
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(50,resBody.limbs[0]);
            RawDragonPlasmaEffects.Tick(resBody,10f,_=>0);
            for(int t=0;t<200;t++) RawDragonPlasmaEffects.Tick(resBody,1f,_=>0);
            check(resBody.brainHealth==100f && resBody.GetStatus<NeuralResilience>().Charges==1,
                "Neural Resilience completely prevents raw plasma brain decay without consuming its charge");
            // Rule 5: Circulation Support skips supported vitals and drains Remaining at 3x speed while preserving real-time ActiveElapsed and >60s check.
            var circBody=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            var circLimb=new Limb{body=circBody,muscleHealth=100,skinHealth=100};circBody.limbs=new[]{circLimb};
            circBody.GetStatus<CirculationSupport>().Remaining=180f;
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(70,circLimb);
            RawDragonPlasmaEffects.Tick(circBody,10f,_=>0);
            var circSt=circBody.GetStatus<RawDragonPlasmaAftereffect>();
            for(int t=0;t<120;t++) RawDragonPlasmaEffects.Tick(circBody,1f,_=>0);
            check(Math.Abs(circSt.Remaining-60f)<0.01f && Math.Abs(circSt.ActiveElapsed-120f)<0.01f
                && circBody.bloodVolume==100f && circBody.bloodOxygen==100f && circBody.fibrillationProgress==0f
                && circBody.internalBleeding>0f && circBody.temperature>37f && circBody.septicShock>0f && circBody.thirst<50f && circLimb.muscleHealth<100f,
                "Circulation Support skips bloodVolume/bloodOxygen/fibrillation and drains Remaining at 3x while ActiveElapsed advances at 1x");
            for(int t=0;t<20;t++) RawDragonPlasmaEffects.Tick(circBody,1f,_=>0);
            check(circSt.Remaining==0f && circBody.brainHealth==100f,
                "With Remaining already <= 60s at 120s elapsed under 3x drain, no brain decay occurs");
            var circBig=new Body{thirst=50,hunger=50,happiness=50,temperature=37f,bloodVolume=100f,bloodOxygen=100f};
            circBig.limbs=new[]{new Limb{body=circBig,muscleHealth=100,skinHealth=100}};
            circBig.GetStatus<CirculationSupport>().Remaining=180f;
            UnityEngine.Random.NextFloat=10f;RawDragonPlasmaEffects.ApplyInject(100,circBig.limbs[0]);
            RawDragonPlasmaEffects.Tick(circBig,10f,_=>0);
            for(int t=0;t<120;t++) RawDragonPlasmaEffects.Tick(circBig,1f,_=>0);
            check(Math.Abs(circBig.GetStatus<RawDragonPlasmaAftereffect>().Remaining-240f)<0.01f && circBig.brainHealth==100f,
                "100mL under Circulation Support still has 240s remaining at 120s real elapsed");
            for(int t=0;t<10;t++) RawDragonPlasmaEffects.Tick(circBig,1f,_=>0);
            check(Math.Abs(circBig.GetStatus<RawDragonPlasmaAftereffect>().Remaining-210f)<0.01f && circBig.brainHealth<100f,
                "Circulation Support 3x drain still triggers brain decay when elapsed > 120s and remaining > 60s");
            DDEN.Shared.Mp.IsRunning=true;DDEN.Shared.Mp.IsServer=false;
            var clientPlasma=new Body{thirst=50,hunger=50,happiness=50};
            var clientOrg=new Limb{body=clientPlasma,muscleHealth=100,skinHealth=100};clientPlasma.limbs=new[]{clientOrg};
            RawDragonPlasmaEffects.ApplyDrink(100,clientPlasma);RawDragonPlasmaEffects.ApplyInject(20,clientOrg);
            check(clientPlasma.vomiter.Vomits==0 && clientPlasma.GetStatus<RawDragonPlasmaAftereffect>().Remaining==0
                && clientPlasma.GetStatus<RawDragonPlasmaAftereffect>().PendingRemaining==0,"Clients cannot apply or queue raw plasma debuff locally");
            clientPlasma.GetStatus<RawDragonPlasmaAftereffect>().Remaining=10;RawDragonPlasmaEffects.Tick(clientPlasma,5f);
            check(clientPlasma.thirst==50 && clientOrg.muscleHealth==100,"Clients leave raw plasma vital drain to host snapshots");
            DDEN.Shared.Mp.IsRunning=false;
        }
    }

    internal static void Inspect(AssemblyDefinition assembly,Action<bool,string> check)
    {
        var types=assembly.MainModule.Types;
        var effects=types.Single(t=>t.Name=="MedicalEffects");
        var apply=effects.Methods.Single(m=>m.Name=="Apply");
        check(apply.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="Schedule")
            &&apply.Body.Instructions.Count(i=>i.Operand is FieldReference f&&f.Name=="bloodVolume"&&i.OpCode==Mono.Cecil.Cil.OpCodes.Stfld)==2,
            "The real regeneration path schedules delayed reconstruction and has distinct limb/facial blood costs");
        foreach(var name in new[]{"RegenerationComa","MedicalTreatment","DragonLifeBlessing","LimbGrowth","CirculationSupport","NeuralAwakening","NeuralResilience","RawDragonPlasmaAftereffect"})
        {
            var status=types.Single(t=>t.Name==name);
            var options=status.CustomAttributes.Single(a=>a.AttributeType.Name=="StatusOptionsAttribute");
            check(options.Properties.Any(p=>p.Name=="SaveEnabled"&&(bool)p.Argument.Value)
                &&options.Properties.Any(p=>p.Name=="ClientAuthoritative"&&!(bool)p.Argument.Value),"Medical statuses must use CCL persistence and host-authoritative ownership: "+name);
        }
        foreach(var name in new[]{"MedicalTreatmentPatch","DragonLifeBlessingPatch"})
            check(!types.Single(t=>t.Name==name).Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).Any(i=>i.Operand is FieldReference f&&f.Name=="bloodVolume"),
                "Blood-volume changes must stay in the authority-guarded circulation helper: "+name);
        var register=types.Single(t=>t.Name=="Registration");
        var medicalRegister=register.Methods.Single(m=>m.Name=="RegisterMedical");
        var spriteCalls=medicalRegister.Body.Instructions.ToList();
        check(spriteCalls.Where((i,index)=>i.Operand is MethodReference m&&m.Name=="LoadSprite"
            &&index>0&&spriteCalls[index-1].OpCode==Mono.Cecil.Cil.OpCodes.Ldc_I4_1).Count()==3,
            "Both injector sprites must retain their common frame so the gun body stays still during loading");
        check(medicalRegister.Body.Instructions.Count(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="MoodleRegistry")==9,
            "Coma, local treatment, Dragon Life Blessing, healing fields and raw plasma aftereffect must all have native-style status displays");
        var pluginInstructions = types.Single(t=>t.Name=="LoongNovaPlugin").Methods.Concat(types.Single(t=>t.Name=="LoongNovaPlugin").NestedTypes.SelectMany(nt=>nt.Methods))
            .Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).ToList();
        var bodyDispatcher = types.Single(t=>t.Name=="BodyUpdateDispatcher").Methods.Single(m=>m.Name=="After").Body.Instructions;
        check(pluginInstructions.Any(i=>i.Operand is TypeReference t&&t.Name=="BodyUpdateDispatcher")
            && bodyDispatcher.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RawDragonPlasmaEffects"&&m.Name=="Tick")
            && pluginInstructions.Any(i=>i.Operand is TypeReference t&&t.Name=="RawDragonPlasmaLastStandPatch"),
            "The real plugin must install BodyUpdateDispatcher (ticking raw dragon plasma) and last-stand patches");
        var lsPatch=types.Single(t=>t.Name=="RawDragonPlasmaLastStandPatch");
        check(lsPatch.CustomAttributes.Any(a=>a.AttributeType.Name=="HarmonyPatch"&&a.ConstructorArguments.Any(x=>x.Value as string=="TryLastStand"))
            && lsPatch.Methods.Single(m=>m.Name=="After").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RawDragonPlasmaEffects"&&m.Name=="Clear"),
            "Last-stand patch must bind Body.TryLastStand and clear raw dragon plasma");
        check(types.Single(t=>t.Name=="CannonRevival").Methods.Single(m=>m.Name=="Fire").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RawDragonPlasmaEffects"&&m.Name=="Clear")
            && types.Single(t=>t.Name=="HealingFieldEffects").Methods.Single(m=>m.Name=="Apply").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RawDragonPlasmaEffects"&&m.Name=="Purge"),
            "Revival direct hits must clear raw dragon plasma and healing fields must purge it");
        var regOrder=register.Methods.Single(m=>m.Name=="Register").Body.Instructions
            .Where(i=>i.Operand is MethodReference m&&(m.Name=="RegisterMedicalLiquids"||m.Name=="RegisterRecipes"||m.Name=="RegisterMaterialStorageRecipes"||m.Name=="RegisterAmpouleFluidRecipes"))
            .Select(i=>((MethodReference)i.Operand).Name).ToList();
        check(regOrder.Count==4&&regOrder[0]=="RegisterMedicalLiquids"&&regOrder[1]=="RegisterRecipes"&&regOrder[2]=="RegisterMaterialStorageRecipes"&&regOrder[3]=="RegisterAmpouleFluidRecipes",
            "Medical liquids register before recipes and new ampoule filling recipes append after material storage recipes");
        var moodleBuilders=types.Single(t=>t.Name=="Registration").NestedTypes
            .SelectMany(t=>t.Methods).Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions).ToList();
        check(moodleBuilders.Any(i=>i.Operand as string=="rawPlasmaBuffName")
            && moodleBuilders.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RawDragonPlasmaRules"&&m.Name=="Severity")
            && moodleBuilders.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="RawDragonPlasmaRules"&&m.Name=="IsCritical")
            && moodleBuilders.Any(i=>i.Operand is MethodReference m&&m.Name=="set_Critical"),
            "Raw dragon plasma moodle must configure dynamic severity and critical flashing red presentation");
        check(!System.Text.RegularExpressions.Regex.IsMatch(LocaleChecks.Chinese(assembly).Value<string>("rawPlasmaBuffDescription") ?? "", @"\d"),
            "Raw dragon plasma moodle description must not expose detailed numeric consequences");
        check(register.Methods.Single(m=>m.Name=="RegisterAmpoule").Body.Instructions.Any(i=>i.Operand as string==MedicalCatalog.DataKey)
            &&!register.Methods.Single(m=>m.Name=="RegisterAmpoule").Body.Instructions.Any(i=>i.Operand as string==CannonRoundRegistry.DataKey),
            "Medical doses must use separate metadata and must not register as cannon ammunition");
        var injector=types.Single(t=>t.Name=="MedicalInjector");
        var inject=injector.Methods.Single(m=>m.Name=="Inject").Body.Instructions;
        int can=inject.ToList().FindIndex(i=>i.Operand is MethodReference m&&m.Name=="CanInject");
        int consume=inject.ToList().FindIndex(i=>i.Operand is MethodReference m&&m.Name=="Consume");
        check(can>=0&&consume>can&&inject.Any(i=>i.Operand is MethodReference m&&m.Name=="get_IsServer"),
            "Medical use must check effect eligibility before consuming and execute on the authority only");
        check(types.Single(t=>t.Name=="GunSaveProvider").Methods.Single(m=>m.Name=="Restore").Body.Instructions.Any(i=>i.Operand as string==MedicalCatalog.InjectorId),
            "Loaded medical injectors must be restored by the production item-save provider");
        check(!injector.Methods.Single(m=>m.Name=="Awake").Body.Instructions.Any(i=>i.Operand is MethodReference m&&(m.Name=="TryGrantSpawnDose"||m.Name=="GrantSpawnDose")),
            "General initialization, including crafting, must not grant a free medical dose");
        check(injector.Methods.Single(m=>m.Name=="GrantSpawnDose").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="TryGrantSpawnDose")
            &&injector.Methods.Single(m=>m.Name=="GrantSpawnDose").Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="get_IsServer"),
            "Explicit spawn doses must still be granted only by the authority and at most once");
        foreach(string source in new[]{"CannonPurchaseAmmoPatch","CannonDropAmmoPatch"})
            check(types.Single(t=>t.Name==source).Methods.Where(m=>m.HasBody).SelectMany(m=>m.Body.Instructions)
                .Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="MedicalInjector"&&m.Name=="GrantSpawnDose"),
                "Only recognized purchase/container-drop sources must supply the injector's initial dose: "+source);
        var visual=injector.Methods.Single(m=>m.Name=="RefreshSprite").Body.Instructions;
        check(visual.Any(i=>i.Operand is FieldReference f&&f.Name=="InjectorLoadedSprite")&&visual.Any(i=>i.Operand is FieldReference f&&f.Name=="InjectorEmptySprite")
            &&visual.Any(i=>i.Operand is MethodReference m&&m.Name=="set_sprite"),"The live renderer must select separate loaded/empty sprites");
        var central=register.Methods.Single(m=>m.Name=="RegisterMedical").Body.Instructions;
        check(central.Any(i=>i.Operand is MethodReference m&&m.DeclaringType.Name=="MedicalInjector"&&m.Name=="Unload")
            &&types.Single(t=>t.Name=="MedicalPatches").Methods.Single(m=>m.Name=="RepairDelegate").Body.Instructions.Any(i=>i.Operand is FieldReference f&&f.Name=="useAction"),
            "The native central use action must unload ampoules and survive CCL delegate snapshots");
        var nativeUse=types.Single(t=>t.Name=="MultiplayerCombat").Methods.Single(m=>m.Name=="SkipNativeInjectorPrefix");
        check(nativeUse.Parameters.Any(p=>p.Name=="__result"&&p.ParameterType.IsByReference)
            &&nativeUse.Body.Instructions.Any(i=>i.OpCode==Mono.Cecil.Cil.OpCodes.Stind_I1),
            "Skipping the duplicate native MP prefix must explicitly allow the original Body.UseItem delegate");
        check(assembly.MainModule.Resources.Any(r=>r.Name.EndsWith("medical-injector-empty.png")),"The empty injector variant must be embedded");
        byte[] SpriteBytes(string name)
        {
            using var stream=((EmbeddedResource)assembly.MainModule.Resources.Single(r=>r.Name.EndsWith("."+name))).GetResourceStream();
            using var memory=new MemoryStream();stream.CopyTo(memory);return memory.ToArray();
        }
        (int Width,int Height) Size(byte[] bytes)=>((bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19],
            (bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23]);
        var loadedArt=SpriteBytes("medical-injector.png");var emptyArt=SpriteBytes("medical-injector-empty.png");
        check(Size(loadedArt)==Size(emptyArt)&&Size(loadedArt).Width==36&&!loadedArt.SequenceEqual(emptyArt),
            "Loaded/empty injector artwork must be distinct while retaining identical small sprite frames");
        check(Size(SpriteBytes("medical-ampoule.png"))==(10,20)&&Size(SpriteBytes("regeneration-ampoule.png"))==(10,20),
            "The two medical ampoule sprites must share their final caliber and length");
        using var mp=AssemblyDefinition.ReadAssembly(GameFiles.Multiplayer);
        check(mp.MainModule.Types.Single(t=>t.FullName=="Together.MedicalSync").Methods.Any(m=>m.Name=="ForceHealth"&&m.IsPublic&&m.IsStatic),
            "Medical health synchronization must match the installed original ForceHealth API");
        var health=mp.MainModule.Types.Single(t=>t.FullName=="Together.CharacterHealthStateSyncPacket").Methods.Single(m=>m.Name=="Apply"&&m.Parameters[0].ParameterType.Name=="Body");
        check(health.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="RestoreDetachedLimb")
            &&health.Body.Instructions.Any(i=>i.Operand is MethodReference m&&m.Name=="RebindLimbHinges"),
            "The installed native health packet must restore regrown limb transforms and hinges on clients");
        using var game=AssemblyDefinition.ReadAssembly(GameFiles.Native);
        foreach(string script in new[]{"GrabberPlant","BounceShroom","SoundCannon","JumpPadScript","PistonScript","BarbedFence"})
            check(game.MainModule.Types.Any(t=>t.Name==script),"Extended trap names must exist in the installed game: "+script);
    }
}
