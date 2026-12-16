using System;
using DDEN.LoongNova;
public class ItemInfo { public delegate void Use(Body body,Item item);public Use useAction;public string category="food";public bool usable=true; }
public class LiquidItemInfo:ItemInfo { public float capacity; }
public class WaterContainerItem { }
public class Item { public string id="testfood";public float condition=1;public ItemInfo Stats=new ItemInfo();public WaterContainerItem Liquid;public T GetComponent<T>()where T:class=>Liquid as T; }
public class Body { public int charType;public float sickness; public void Eat(float hunger,float fat,int type) { throw new Exception("Food callback must never execute"); }public void Drink(float water){throw new Exception("Food callback must never execute");} }
internal static class Program
{
    private static int checks;
    private static void Check(bool ok,string message){checks++;if(!ok)throw new Exception(message);}
    private static void Main()
    {
        Check(Math.Abs(NutritionQualityRules.Recover(50,30)-53)<0.00001f,"Thirty seconds heals three health/mood points");
        Check(NutritionQualityRules.Recover(99.99f,1)==100 && NutritionQualityRules.Recover(110,1)==110,
            "Recovery caps at normal without reducing an existing bonus");
        Check(Math.Abs(NutritionQualityRules.Weight(-10,30)+8.2f)<0.00001f,"Underweight compensates moderately (+1.8 over thirty seconds)");
        Check(NutritionQualityRules.Weight(-0.05f,1)==0 && NutritionQualityRules.Weight(0.01f,1)==0 && NutritionQualityRules.Weight(0,30)==0,
            "Weight alignment clamps at zero from either side without overshooting");
        Check(Math.Abs(NutritionQualityRules.Weight(10,30)-9.55f)<0.00001f
            && NutritionQualityRules.UnderweightRatePerSecond > NutritionQualityRules.OverweightRatePerSecond,
            "Overweight aligns gently toward zero at a lower rate than underweight");
        Check(Math.Abs(NutritionQualityRules.HealBone(100,30)-94f)<0.00001f
            && NutritionQualityRules.HealBone(3,30)==0 && NutritionQualityRules.HealBone(0,30)==0
            && NutritionQualityRules.HealBone(50,-1)==50 && NutritionQualityRules.HealBone(50,float.NaN)==50
            && double.IsNaN(NutritionQualityRules.HealBone(float.NaN,1)),
            "Satisfied moodle provides mild fracture healing without negative/NaN corruption");
        Check(NutritionQualityRules.Recover(50,0)==50 && NutritionQualityRules.Weight(-5,-1)==-5 && NutritionQualityRules.Weight(5,-1)==5
            && NutritionQualityRules.Weight(-5,float.NaN)==-5 && NutritionQualityRules.Weight(5,float.PositiveInfinity)==5,
            "Paused or invalid steps cannot mutate health, mood or weight");
        var state=new NutritionState();Check(state.Amount==0,"New device is empty");
        Check(!state.Add(float.NaN)&&!state.Add(float.PositiveInfinity)&&!state.Add(-1),"Invalid food values rejected");
        Check(state.Add(1000)&&!state.Add(1)&&state.Amount==1000,"Full capacity is atomic and rejects overflow");
        for(int i=0;i<50;i++)Check(state.Consume()==20,"Full servings");
        Check(state.Amount==0&&state.Consume()==0,"Empty remains usable without generating food");
        Check(state.Add(7.5f)&&state.Consume()==7.5f&&state.Amount==0,"Fractional last serving");
        state.Add(246.5f);var copy=new NutritionState();Check(copy.Restore(state.Capture())&&copy.Amount==246.5f&&copy.Revision==state.Revision,"Exact save roundtrip");
        var food=new Item();food.Stats.useAction=(body,item)=>{body.Eat(9,0.1f,2);body.Drink(4);item.condition-=0.5f;};
        Check(SolidFoodNutrition.TryValue(food,out float v)&&v==58,"Two banana bites: 18 food plus 8 water at five nutrient units per water");
        food.condition=0.5f;Check(SolidFoodNutrition.TryValue(food,out v)&&v==29,"Remaining portion only");
        food.condition=0.1f;Check(SolidFoodNutrition.TryValue(food,out v)&&v==29,"Native final bite semantics");
        food.condition=0;Check(!SolidFoodNutrition.TryValue(food,out v),"Empty food rejected");food.condition=1;
        food.id="nondescriptcan";Check(!SolidFoodNutrition.TryValue(food,out v),"Unmarked can rejected");food.id="testfood";
        food.Liquid=new WaterContainerItem();Check(!SolidFoodNutrition.TryValue(food,out v),"Liquid component rejected");food.Liquid=null;
        var action=food.Stats.useAction;food.Stats=new LiquidItemInfo{capacity=100,useAction=action};Check(!SolidFoodNutrition.TryValue(food,out v),"Liquid definitions rejected even without component");
        food.Stats=new LiquidItemInfo{capacity=0,useAction=action};
        Check(SolidFoodNutrition.TryValue(food,out v)&&v==58,"Solid custom items inheriting LiquidItemInfo are accepted when they have no fluid capacity");
        food.Stats=new ItemInfo{useAction=(body,item)=>{body.Eat(14,1.2f,1);item.condition-=0.334f;}};
        Check(SolidFoodNutrition.TryValue(food,out v)&&v==42,"Three burger bites without losing rounding information");
        food.Stats.useAction=(body,item)=>{if(item.condition>0){body.Eat(12,0.5f,1);item.condition-=0.5f;}};
        Check(SolidFoodNutrition.TryValue(food,out v)&&v==24,"Native dishes with a nonempty-item guard remain convertible");
        food.Stats.useAction=(body,item)=>{body.Eat(18,0,2);body.Drink(2);if(body.charType!=1)body.sickness+=3;item.condition-=0.5f;};
        Check(SolidFoodNutrition.TryValue(food,out v)&&v==56,"Unrelated species side effects do not block safe valuation of native foliage meals");
        int dynamic=10;food.Stats.useAction=(body,item)=>{body.Eat(dynamic,0,0);item.condition-=0.5f;};
        Check(!SolidFoodNutrition.TryValue(food,out v),"Unknown dynamic recipes are not guessed");
        food.Stats.useAction=(body,item)=>{if(item.condition>0.4f)body.Eat(10,0,0);item.condition-=0.5f;};
        Check(!SolidFoodNutrition.TryValue(food,out v),"Conditional effects rejected");
        food.Stats.useAction=(body,item)=>{item.condition-=0.5f;};Check(!SolidFoodNutrition.TryValue(food,out v),"Food classification alone is insufficient");
        Console.WriteLine("PASS "+checks+" nutrient reserve / static food inspection checks");
    }
}
