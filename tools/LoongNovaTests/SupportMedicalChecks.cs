using System;
using System.Linq;
using CUCoreLib.Helpers;
using DDEN.LoongNova;
using DDEN.Shared;
using Newtonsoft.Json.Linq;
internal static class SupportMedicalChecks
{
    internal static void Run(Action<bool,string> check)
    {
        Mp.IsRunning=Mp.IsServer=false;
        foreach(float frame in new[]{0.02f,0.1f,1f,5f})
        {
            var body=new Body{bloodVolume=40,bloodOxygen=50,bloodPressure=60,heartRate=150,fibrillationProgress=20,shock=20};
            SupportMedicalEffects.Apply(body,MedicalCatalog.CirculationId);
            float elapsed=0;while(elapsed<60){float step=Math.Min(frame,60-elapsed);SupportMedicalEffects.Tick(body,step);elapsed+=step;}
            check(Math.Abs(body.bloodVolume-70)<0.02 && body.bloodOxygen==100 && body.bloodPressure==120 && body.heartRate==70
                && body.fibrillationProgress==0 && body.shock==0,"Sixty seconds supports circulation at every frame rate without filling blood instantly");
            check(body.GetStatus<CirculationSupport>().Remaining==0 && Math.Abs(body.GetStatus<CirculationSupport>().Recovery-60)<0.01
                && body.consciousness==0,"Circulation support transitions exactly once to sixty seconds of exhaustion coma");
            SupportMedicalEffects.Apply(body,MedicalCatalog.AwakeningId);SupportMedicalEffects.AwakeFloor(body);
            check(body.consciousness==0,"Awakening cannot cancel circulation exhaustion coma");
            SupportMedicalEffects.Tick(body,60);
            check(body.GetStatus<CirculationSupport>().Recovery==0,"Exhaustion has a finite timer");
        }
        var wakeBody=new Body{consciousness=10};var painful=new Limb{body=wakeBody,pain=100};wakeBody.limbs=new[]{painful};
        SupportMedicalEffects.Apply(wakeBody,MedicalCatalog.AwakeningId);SupportMedicalEffects.AwakeFloor(wakeBody);
        check(wakeBody.consciousness==80,"Awakening supplies the agreed consciousness floor");
        SupportMedicalEffects.Tick(wakeBody,1);check(painful.pain==70,"Awakening relieves pain without healing tissue");
        wakeBody.GetStatus<RegenerationComa>().Remaining=60;wakeBody.consciousness=0;SupportMedicalEffects.AwakeFloor(wakeBody);
        check(wakeBody.consciousness==0,"Regeneration coma takes precedence over awakening");wakeBody.GetStatus<RegenerationComa>().Remaining=0;
        SupportMedicalEffects.Tick(wakeBody,179);
        check(wakeBody.GetStatus<NeuralAwakening>().Remaining==0 && wakeBody.GetStatus<NeuralAwakening>().Sleep==90
            && wakeBody.sleeping && wakeBody.consciousness<=10,"Awakening expires into ninety seconds of real sleep");
        var wakeGuard=typeof(SupportMedicalPatch).GetMethod("AllowWake",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        check(!(bool)wakeGuard.Invoke(null,new object[]{wakeBody}),"Native automatic wake-up cannot cut the forced ninety-second sleep short");
        var sleeping=JObject.FromObject(wakeBody.GetStatus<NeuralAwakening>()).ToObject<NeuralAwakening>();
        check(sleeping.Sleep==90 && sleeping.OwnsSleep,"The sleep aftereffect and ownership survive saving");
        wakeBody.GetStatus<NeuralAwakening>().Sleep=sleeping.Sleep;
        SupportMedicalEffects.Tick(wakeBody,90);check(!wakeBody.sleeping && wakeBody.GetStatus<NeuralAwakening>().Sleep==0,"The completed aftereffect releases its own sleep");
        check((bool)wakeGuard.Invoke(null,new object[]{wakeBody}),"Native waking is restored once this dose's sleep ends");
        Mp.IsRunning=Mp.IsServer=Mp.CoreReady=true;
        var host=new Body{NetworkBody=new OfflineNetBody()};int pushes=OfflineMedicalSync.Pushes;
        SupportMedicalEffects.Apply(host,MedicalCatalog.CirculationId);SupportMedicalEffects.Tick(host,60);
        check(host.Ragdolls==1 && OfflineMedicalSync.Pushes==pushes+1,"A host aftereffect transition causes one ragdoll and one native health push");
        for(int frame=0;frame<60;frame++)SupportMedicalEffects.Tick(host,0.02f);
        check(host.Ragdolls==1 && OfflineMedicalSync.Pushes==pushes+1,"Holding exhaustion never produces a per-frame stream of native health packets");
        var client=new Body{bloodVolume=30};Mp.IsRunning=true;Mp.IsServer=false;SupportMedicalEffects.Apply(client,MedicalCatalog.CirculationId);
        SupportMedicalEffects.Tick(client,10);check(client.bloodVolume==30,"Clients count down but never apply independent circulation recovery");Mp.IsRunning=false;
        foreach(int eyes in new[]{1,2})foreach(bool jaw in new[]{false,true})
        {
            var faceBody=new Body{eyeGone=true,bothEyesGone=eyes==2,disfigured=jaw,bloodVolume=100};
            var head=new Limb{body=faceBody,isHead=true,isVital=true,muscleHealth=80,skinHealth=70};faceBody.limbs=new[]{head};
            check(MedicalEffects.CanInject(head,MedicalCatalog.RegenerationId),"Missing eyes/jaw admit regeneration on an intact head");
            MedicalEffects.Apply(head,MedicalCatalog.RegenerationId);
            check(faceBody.bloodVolume==90 && faceBody.GetStatus<RegenerationComa>().Remaining==60
                && head.muscleHealth==80 && head.skinHealth==70,"Facial regeneration costs five percent actual blood and coma without quartering head health");
            var saved=JObject.FromObject(head.GetStatus<LimbGrowth>()).ToObject<LimbGrowth>();
            check(saved.FaceTargets!=0 && saved.Remaining==45,"Facial targets persist through a saved countdown");
            UnityEngine.Time.deltaTime=44;LimbGrowthPatch.Grow(faceBody);check(faceBody.eyeGone,"No face regrowth before the deadline");
            UnityEngine.Time.deltaTime=1;LimbGrowthPatch.Grow(faceBody);
            check(!faceBody.eyeGone && !faceBody.bothEyesGone && !faceBody.disfigured,"Planned facial structures recover after forty-five seconds");
            check(!MedicalEffects.CanInject(head,MedicalCatalog.RegenerationId),"An intact face cannot waste another regeneration dose");
        }
        var noFace=new Body{disfigured=true};var noFaceHead=new Limb{body=noFace,isHead=true};noFace.limbs=new[]{noFaceHead};
        MedicalEffects.Apply(noFaceHead,MedicalCatalog.RegenerationId);noFaceHead.dismembered=true;UnityEngine.Time.deltaTime=45;LimbGrowthPatch.Grow(noFace);
        check(noFace.disfigured && noFaceHead.GetStatus<LimbGrowth>().FaceTargets==0,"Severing the injection site cancels saved face regrowth");
        var brain=new Body{usedNeuralBooster=true,brainHealth=60,brainGrowSickness=1200};
        brain.limbs=new[]{new Limb{body=brain}};
        SupportMedicalEffects.Apply(brain,MedicalCatalog.ResilienceId);
        check(brain.brainHealth==70 && brain.brainGrowSickness==0 && brain.GetStatus<NeuralResilience>().Charges==1,"Resilience repairs ten brain points, cures growth syndrome and grants one visible charge");
        SupportMedicalEffects.Apply(brain,MedicalCatalog.ResilienceId);check(brain.GetStatus<NeuralResilience>().Charges==1,"Repeated resilience never stacks protection charges");
        var unused=new Body();SupportMedicalEffects.Apply(unused,MedicalCatalog.ResilienceId);
        var firstUse=new NeuralBoosterTolerance.ProtectedUse((b,it)=>{b.usedNeuralBooster=true;it.condition=0;});
        firstUse.Invoke(unused,new Item{condition=1});
        check(unused.GetStatus<NeuralResilience>().Charges==1,"An ordinary first booster dose does not waste the extra-dose protection");
        var savedTolerance=JObject.FromObject(unused.GetStatus<NeuralResilience>()).ToObject<NeuralResilience>();
        check(savedTolerance.Charges==1,"The one-dose protection survives a status save roundtrip");
        ItemInfo.Use native=(body,item)=>
        {
            if(item.condition<=0)return;
            if(body.usedNeuralBooster){body.brainHealth-=30;body.bothEyesGone=body.eyeGone=true;body.limbs[0].muscleHealth*=0.2f;}
            body.usedNeuralBooster=true;body.maxSpeed*=1.25f;body.moveForce*=1.25f;body.jumpSpeed*=1.2f;
            body.brainHealth+=10;body.brainGrowSickness=1200;item.condition=0;
        };
        var dose=new Item{condition=1};var booster=new NeuralBoosterTolerance.ProtectedUse(native);
        brain.brainGrowSickness=100;float beforeBrain=brain.brainHealth;booster.Invoke(brain,dose);
        check(brain.brainHealth==beforeBrain+10 && !brain.eyeGone && brain.limbs[0].muscleHealth==100
            && brain.maxSpeed==1.25f && brain.brainGrowSickness==0 && brain.GetStatus<NeuralResilience>().Charges==0,
            "One protected repeat booster keeps all native gains, skips injury and overgrowth and consumes its moodle charge");
        dose.condition=1;beforeBrain=brain.brainHealth;booster.Invoke(brain,dose);
        check(brain.eyeGone && brain.brainHealth==beforeBrain-20 && brain.limbs[0].muscleHealth==20,"The next repeat use retains native penalties once protection is exhausted");
        SupportMedicalEffects.Apply(brain,MedicalCatalog.ResilienceId);brain.brainGrowSickness=73;dose.condition=1;
        var failed=new NeuralBoosterTolerance.ProtectedUse((b,it)=>throw new InvalidOperationException());
        try{failed.Invoke(brain,dose);}catch(InvalidOperationException){}
        check(brain.usedNeuralBooster && brain.brainGrowSickness==73 && brain.GetStatus<NeuralResilience>().Charges==1,
            "A failed native use restores the penalty flags and does not spend protection");
        check(SupportMedicalRules.Brain(99)==100 && SupportMedicalRules.Brain(110)==110,"Brain repair never reduces bonus integrity or overshoots normal health");
        Mp.IsRunning=Mp.IsServer=false;
    }
}
