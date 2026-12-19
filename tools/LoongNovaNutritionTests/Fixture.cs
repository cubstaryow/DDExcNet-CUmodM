using System;
using DDEN.LoongNova;
public class ItemInfo { public delegate void Use(Body body,Item item);public Use useAction;public string category="food";public bool usable=true; }
public class LiquidItemInfo:ItemInfo { public float capacity; }
public class WaterContainerItem { }
namespace UnityEngine { public static class Object { public static void Destroy(object obj) {} } }
public class NonDescriptCan { public float foodValue; public float waterValue; }
public static class FakeTuning { public static float BaoziHunger => 14f; public static float BaoziConditionCost => 0.25f; }
public class Item { public string id="testfood";public float condition=1;public ItemInfo Stats=new ItemInfo();public WaterContainerItem Liquid;public NonDescriptCan Can;public Item gameObject => this;public T GetComponent<T>()where T:class=>Liquid as T;public object GetComponent(string name)=>name=="NonDescriptCan"?Can:null; }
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
        Check(Math.Abs(NutritionQualityRules.Weight(-10,30)+2.8f)<0.00001f,"Underweight compensates at 4x rate (+7.2 over thirty seconds)");
        Check(NutritionQualityRules.Weight(-0.1f,1)==0 && NutritionQualityRules.Weight(0.04f,1)==0 && NutritionQualityRules.Weight(0,30)==0,
            "Weight alignment clamps at zero from either side without overshooting");
        Check(Math.Abs(NutritionQualityRules.Weight(10,30)-8.2f)<0.00001f
            && NutritionQualityRules.UnderweightRatePerSecond > NutritionQualityRules.OverweightRatePerSecond,
            "Overweight aligns toward zero at 4x rate (still lower than underweight)");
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
        food.id="nondescriptcan";Check(!SolidFoodNutrition.TryValue(food,out v),"Unmarked can without component rejected");
        food.Can=new NonDescriptCan{foodValue=10f,waterValue=2f};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-100f)<0.001f,"NonDescriptCan with component priced across 5 bites");
        food.Can=null;food.id="testfood";

        // Custom-category food (e.g. cookedanimalflesh / geofruit)
        food.Stats=new ItemInfo{category="custom",useAction=(body,item)=>{body.Eat(8.5f,1f,1);item.condition--;}};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-8.5f)<0.001f,"Custom-category solid foods are accepted");

        // Single-use zeroing condition (spicevineleaf / heatfernsponge)
        food.Stats=new ItemInfo{category="custom",useAction=(body,item)=>{item.condition=0f;body.Eat(8f,0.15f,2);}};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-8f)<0.001f,"Single-use condition=0 foods are accepted");

        // Destroy(item.gameObject) single-use food (exposedcore)
        food.Stats=new ItemInfo{category="custom",useAction=(body,item)=>{body.Eat(12f,1f,0);body.Drink(15f);UnityEngine.Object.Destroy(item.gameObject);}};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-87f)<0.001f,"Destroy-on-eat foods are accepted");

        // Branching food with random fat arg (browncap-style): takes conservative min food (7f)
        food.Stats=new ItemInfo{category="custom",useAction=(body,item)=>{
            item.condition--;
            float r=body.sickness;
            if(r<20f)body.Eat(10f,r,0);
            else if(r<50f)body.Eat(10f,r*0.5f,0);
            else body.Eat(7f,r,0);
        }};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-7f)<0.001f,"Branching foods use conservative minimum nutrition");

        // Many sequential non-sensitive branches (funguschunk-style) finish in O(N)
        food.Stats=new ItemInfo{category="custom",useAction=(body,item)=>{
            item.condition--;body.Eat(10f,0.25f,0);
            if(body.charType==1)body.sickness+=1;if(body.charType==2)body.sickness+=2;if(body.charType==3)body.sickness+=3;
            if(body.charType==4)body.sickness+=4;if(body.charType==5)body.sickness+=5;if(body.charType==6)body.sickness+=6;
            if(body.charType==7)body.sickness+=7;if(body.charType==8)body.sickness+=8;if(body.charType==9)body.sickness+=9;
            if(body.charType==10)body.sickness+=10;if(body.charType==11)body.sickness+=11;if(body.charType==12)body.sickness+=12;
        }};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-10f)<0.001f,"Sequential non-sensitive branches complete cleanly");

        // Mod food using static property getters + Math.Max(0f, item.condition - cost) (Baozi-style)
        food.Stats=new ItemInfo{category="food",useAction=(body,item)=>{
            if(body==null||item==null)return;
            body.Eat(FakeTuning.BaoziHunger,1f,0);
            item.condition=Math.Max(0f,item.condition-FakeTuning.BaoziConditionCost);
        }};
        Check(SolidFoodNutrition.TryValue(food,out v)&&Math.Abs(v-56f)<0.001f,"Mod foods with static config getters and Math.Max deduction are accepted");
        food.Liquid=new WaterContainerItem();Check(!SolidFoodNutrition.TryValue(food,out v),"Liquid component rejected");food.Liquid=null;
        var action=food.Stats.useAction;food.Stats=new LiquidItemInfo{capacity=100,useAction=action};Check(!SolidFoodNutrition.TryValue(food,out v),"Liquid definitions rejected even without component");
        food.Stats=new LiquidItemInfo{capacity=0,useAction=action};
        Check(SolidFoodNutrition.TryValue(food,out v)&&v==56,"Solid custom items inheriting LiquidItemInfo are accepted when they have no fluid capacity");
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
