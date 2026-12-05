using DDEN.LoongNova;
using UnityEngine;

internal static class JumpPatchChecks
{
    // Invoke the real prefixes/postfixes around controlled native outcomes. No Unity simulation is claimed.
    internal static void Run(PoweredExoskeleton exo,Body body,Action<bool,string> check,Action<float,float,string> near)
    {
        var previousVelocity=body.rb.velocity;
        float energy=exo.State.Cell.Energy;
        bool favourite=exo.State.Cell.Favourite;
        var slot=new InventorySlot{limb=body.limbs[0]};
        float carried=32; ExoPatches.Encumbrance(body,ref carried);
        near(carried,12,"actual native encumbrance result receives 20u compensation");
        float nativeForce=1; ExoPatches.MuscleForce(slot,ref nativeForce);
        near(nativeForce,1.25f,"actual arm output patch boosts healthy muscle after native cap");
        nativeForce=0; ExoPatches.MuscleForce(slot,ref nativeForce);
        near(nativeForce,0,"actual arm patch cannot revive broken muscle");
        nativeForce=0.4f; ExoPatches.MuscleForce(slot,ref nativeForce);
        near(nativeForce,0.5f,"actual arm patch preserves injury discount");
        nativeForce=1; ExoPatches.MuscleForce(new InventorySlot(),ref nativeForce);
        near(nativeForce,1,"unattached inventory slot is unaffected");
        for(int i=0;i<10;i++)
        {
            nativeForce=1; ExoPatches.MuscleForce(slot,ref nativeForce);
            near(nativeForce,1.25f,"arm result is recomputed without accumulating buffs");
        }

        // Successful native jump: cooldown advances and the original game sets an upward impulse.
        ExoPatches.BeforeJump(0,out var before);
        body.rb.velocity=new Vector2(2,10);
        ExoPatches.AfterJump(body,0.2f,before);
        near(body.rb.velocity.y,12,"successful native jump receives 20 percent assistance");
        near(body.rb.velocity.x,2,"jump assistance preserves horizontal impulse");
        body.rb.velocity=new Vector2(2,14.4f); ExoPatches.AfterJump(body,0.2f,0);
        near(body.rb.velocity.y,17.28f,"exoskeleton composes with existing belt impulse without replacing it");
        body.rb.velocity=new Vector2(2,12);
        for(int i=0;i<10;i++)
        {
            ExoPatches.BeforeJump(0.2f,out before);
            ExoPatches.AfterJump(body,0.2f,before);
            near(body.rb.velocity.y,12,"rejected repeated jump cannot compound upward speed");
        }
        body.rb.velocity=new Vector2(2,10); ExoPatches.BeforeJump(0,out before);
        ExoPatches.AfterJump(body,0,before);
        near(body.rb.velocity.y,10,"failed native jump does not create assistance");
        foreach(float velocity in new[]{0f,-5f})
        {
            body.rb.velocity=new Vector2(2,velocity); ExoPatches.AfterJump(body,0.2f,0);
            near(body.rb.velocity.y,velocity,"zero or falling native output receives no upward impulse");
        }
        exo.State.Cell.Set(true,0,favourite);
        body.rb.velocity=new Vector2(2,10); ExoPatches.AfterJump(body,0.2f,0);
        near(body.rb.velocity.y,10,"depleted exoskeleton cannot assist a successful jump");
        nativeForce=1; ExoPatches.MuscleForce(slot,ref nativeForce);
        near(nativeForce,1,"depleted exoskeleton loses muscle assistance");
        exo.State.Cell.Set(true,energy,favourite);
        ExoFeature.Available=false;
        body.rb.velocity=new Vector2(2,10); ExoPatches.AfterJump(body,0.2f,0);
        near(body.rb.velocity.y,10,"feature fallback disables jump assistance");
        nativeForce=1; ExoPatches.MuscleForce(slot,ref nativeForce);
        near(nativeForce,1,"feature fallback disables muscle assistance");
        ExoFeature.Available=true;
        body.rb.velocity=previousVelocity;
        check(exo.State.Cell.Energy==energy,"bonus evaluation itself never manufactures or consumes charge");
    }
}
