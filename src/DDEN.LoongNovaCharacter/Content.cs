using System;
using System.Collections.Generic;
using CUCharacterLib;
using CUCoreLib.Helpers;
using UnityEngine;

namespace DDEN.LoongNovaCharacter
{
    internal static class Content
    {
        internal const string CharacterId = "dden.loongnova.character";

        internal static CharacterDefinition Create()
        {
            return new CharacterDefinition
            {
                Id = CharacterId,
                Template = "experiment",
                Name = new LocalizedText("龙域武库 · 龙裔", "LoongNova · Dragonkin"),
                ShortName = new LocalizedText("龙裔", "DRAGONKIN"),
                Description = new LocalizedText(
                    "出发前，祂只留下一句话：\n吾已知晓汝之愿。\n\n心智更加成熟，龙血在血管中低鸣。",
                    "Before departing, only one sentence remained:\nI have already known thy wish.\n\nA maturer mind, and dragon blood humming in the veins."),
                Quirks = new LocalizedText(
                "[嗜血] 肉食与生物之死令吾心潮澎湃；其余来源有限。\n[龙之体质] 万物皆可食，食之无害。\n[龙之心智] 精神抹除于吾无效。\n[龙化原液处理] 原液饮而无害，初得半效，智愈高则效愈强。\n[龙之傲慢] 不屑于使用人类工具，即使祂的力量被世界压制。\n[龙裔特质] “吾为龙族，为何需要使用效率低下的工具？”\n[龙之爪] 力愈强则爪愈利，掘愈疾，不复磨损。\n[无芯片] 人类不可为吾安装这种人造物……\n[适应之龙躯] 龙终会拿到属于祂的力量...\n[龙鳞自洁] 体质越强，越不易沾污。停止沾污 5 秒后，龙鳞会自行洁净。\n[恒温物种] 不受任何温度影响。",
                "[Bloodthirst] Meat and the death of living creatures stir the heart fully; other sources are limited.\n[Dragon Constitution] All food may be eaten without harm.\n[Dragon Mind] Mind-wipe has no hold on me.\n[Dragon Plasma] Raw fluids nourish without poison at half strength, improving with INT.\n[Draconic Pride] Disdains human tools, even when His power is suppressed by the world.\n[Dragonkin Trait] \"I am a dragon; why would I need to use inefficient tools?\"\n[Dragon Claws] Claws strike and dig harder with STR, and never wear.\n[Unchipped] Humans shall not plant their artifice in me...\n[Adaptive Dragon Body] The dragon will reclaim His power...\n[Self-Cleaning Scales] Higher RES reduces dirt buildup and speeds cleaning, which begins after 5 seconds without new stains.\n[Homeotherm] Unaffected by any temperature."),
                Stats = new CharacterStats
                {
                    Strength = 12,
                    Resilience = 12,
                    Intelligence = 12,
                    StrengthGain = 1.5f,
                    ResilienceGain = 1.5f,
                    IntelligenceGain = 1.5f
                },
                Portrait = LoadPortrait(),
                Tint = Color.white,
                BodySpriteResolver = AppearanceTicks.Resolve,
                MedicalHeadResolver = AppearanceTicks.ResolveMedicalHead,
                PreventInjury = (body, kind, limb) => Traits.Adaptive(body),
                Dialogue = BuildDialogue(),
                DefaultDialogue = new LocalizedText(
                    SpeechZh("……吾心已有定见，无需多言。"),
                    SpeechEn("...My mind is made up; no more words are needed.")),
                PauseQuotes = BuildPauseQuotes(),
                TalkReplacements = BuildTalkReplacements(),
                // Generic behaviour is declared through CUCharacterLib's modifier profile (0.4.3+):
                // the library owns the stamina/hunger/thirst patches and the mood guard; only the
                // dragonkin-specific food/plasma/claw/corpse/homeotherm rules stay in this mod.
                Modifiers = new CharacterModifierProfile
                {
                    ArmorMultiplier = DragonTuning.BaseArmor,
                    WeightCapacityMultiplier = 2f,
                    MoveSpeedMultiplier = 1.2f,
                    JumpSpeedMultiplier = 1.2f,
                    BloodCapacityLiters = 6f,
                    StaminaDrainMultiplier = DragonTuning.StaminaDrainMultiplier,
                    HungerRateMultiplier = DragonTuning.HungerRateMultiplier,
                    ThirstRateMultiplier = DragonTuning.ThirstRateMultiplier,
                    MoodFloor = DragonTuning.MoodFloor,
                    NegativeMoodLossMultiplier = DragonTuning.NegativeMoodLossMultiplier,
                    OrdinaryMoodGainMultiplier = DragonTuning.OrdinaryMoodGainMultiplier,
                    NauseaImmunity = true,
                    InternalBleedingRecovery = HiddenTraits.InternalBleedingRecoveryPerSecond,
                    // Corpse sight/dig immunity is enforced by the library's snapshot guard; no charType borrowing.
                    CorpsePenaltyImmunity = true
                }
            };
        }

        private static List<CharacterDialogueLine> BuildDialogue()
        {
            var list = new List<CharacterDialogueLine>();
            void Add(string key, string zh, string en)
            {
                list.Add(new CharacterDialogueLine
                {
                    Key = key,
                    Chinese = new List<string> { SpeechZh(zh) },
                    English = new List<string> { SpeechEn(en) }
                });
            }

            Add("wakeup", "……吾已醒来。汝之所愿，吾已听见。", "...I am awake. Thy wish has reached me.");
            Add("eatGood", "尚可。温热之物，也算一种慰藉。", "Passable. Warm food is a kind of solace, I suppose.");
            Add("eatBad", "……此物，配不上吾之胃口。", "...That thing is beneath my appetite.");
            Add("eatMediocre", "果腹而已。称不上满足。", "It fills the belly. It does not satisfy.");
            Add("refuseEat", "……不。此物不合吾意。", "...No. That food does not please me.");
            Add("refuse", "吾意已决，无须再劝。", "My mind is made up; do not press me.");
            Add("full", "已足了。再好的珍馐，也需留有余地。", "Enough. Even the finest dish deserves moderation.");
            Add("hungry", "腹中空鸣。该寻些血食了。", "My stomach growls. Time to hunt for something raw.");
            Add("starving", "饥饿会唤醒龙的本能……别靠吾太近。", "Hunger wakes the dragon's instinct... do not stand too close.");
            Add("thirsty", "水。或者一杯尚未处理的原液。", "Water. Or a cup of unprocessed plasma.");
            Add("dehydrated", "喉间干涸……龙血也需水的滋养。", "My throat is parched... even dragon blood needs water.");
            Add("exhausted", "气力见底了……让吾歇口气，缓一缓。", "My strength is spent... let me catch my breath for a moment.");
            Add("tired", "眼皮沉了。让吾歇息片刻。", "My eyelids grow heavy. Let me rest a while.");
            Add("verytired", "再撑下去，便不是勇武，是愚蠢了。", "Pushing on now would be folly, not valor.");
            Add("exerted", "气息微乱……让吾缓一缓。", "My breath is uneven... give me a moment.");
            Add("encumbered", "这负担……连龙翼也会感到沉重。", "This burden... even dragon wings would feel its weight.");
            Add("pain", "痛觉尚在，说明这副躯壳还活着。", "Pain remains; this flesh is still alive.");
            Add("bigpain", "唔……有意思。再来。", "Hmph... interesting. Again.");
            Add("hitbycreature", "大胆。汝可知自己在碰什么？", "Bold. Dost thou know what thou art touching?");
            Add("hitgroundhard", "大地倒是不曾学会温柔。", "The ground has never learned gentleness.");
            Add("fallscream", "……失足而已，不必惊慌。", "...Merely a misstep; no cause for alarm.");
            Add("bleeding", "血在流。无妨，龙躯会把它收回。", "Blood flows. No matter; this body will reclaim it.");
            Add("bleedingheavy", "伤势不轻……吾需立刻处置。", "This wound is grave... I must tend to it at once.");
            Add("sick", "区区病痛，也想困住龙？", "A mere sickness thinks it can bind a dragon?");
            Add("verysick", "……汝等凡人，最好离吾远一些。", "...Thou mortals had best stay back.");
            Add("vomit", "……这点小恙，还不足以让吾失态。", "...A trifling ailment is not enough to unmake my composure.");
            Add("vomitblood", "……啧。龙血不该洒在此处。", "...Tch. Dragon blood should not be spilled here.");
            Add("limbskin", "皮肉之伤，尚在可承受之列。", "A wound to skin and flesh is still within endurance.");
            Add("limbmuscle", "筋肉在抗议了。吾会放慢些。", "My muscles protest. I shall slow down.");
            Add("limbinfected", "污秽正侵蚀伤口……得清理干净。", "Filth is creeping into the wound... it must be cleansed.");
            Add("braindamaged", "脑海里有回声……吾之记忆，不该如此模糊。", "Echoes in my skull... my memories should not blur like this.");
            Add("cantBreathe", "……气……被夺走了……", "...Breath... taken from me...");
            Add("confused", "……思绪有些散乱。让吾理一理。", "...My thoughts are scattered. Let me gather them.");
            Add("depressed", "龙也会疲倦。让吾独自待一会儿。", "Even dragons tire. Leave me alone for a while.");
            Add("sad", "吾已知晓汝之愿。只是……还需一些时间。", "I have known thy wish. Only... I need a little time.");
            Add("miserable", "这副躯壳与这片荒原，今日都不肯饶人。", "Neither this flesh nor this wasteland is merciful today.");
            Add("gloomy", "阴云压顶，连龙息也显得沉闷。", "Under this heavy sky, even my breath feels dull.");
            Add("angeronitem", "……此物最好识趣些。", "...That thing had better know its place.");
            Add("opiated", "……暖洋洋的。倒也不坏。", "...Warm and weightless. Not unpleasant.");
            Add("opiatedsad", "暖意仍在，心里却空了一块。", "The warmth remains, yet something in my chest feels hollow.");
            Add("opiatewithdrawal", "药效退去……身体在讨债了。", "The drug fades... and my body comes to collect its debt.");
            Add("dirty", "尘垢沾身。龙虽不娇贵，也爱洁净。", "Dust clings to me. A dragon is not delicate, but I do prefer cleanliness.");
            Add("wet", "湿透了。好在龙息的温度不会因此熄灭。", "Soaked through. At least my breath's warmth does not drown.");
            Add("cold", "区区寒意，撼不动吾恒定之体温。", "Mere cold cannot shake my fixed body heat.");
            Add("freezing", "风雪再烈，也到不了吾的骨血深处。", "However fierce the storm, it cannot reach the core of my blood.");
            Add("hot", "热浪迎面，倒像是旧巢的气息。", "Heat washes over me, like the breath of an old nest.");
            Add("warm", "暖意正好。这样便好。", "A pleasant warmth. This will do.");
            Add("selfharm", "……伤害自己，并非吾所愿。", "...Harm done to myself is not what I wish.");
            Add("suicide", "若这是唯一的归途……吾会走得体面。", "If this is the only road home... I will walk it with dignity.");
            Add("selfdestruct", "倒计时已响起。汝等，退后。", "The countdown has begun. Stand back, all of you.");
            Add("lastmoments", "……原来，这就是吾之终末么。", "...So this is where my tale ends.");
            Add("murderregret", "吾记得这张脸。也记得那一刻的自己。", "I remember that face. And who I was in that moment.");
            Add("breakcorpse", "死者已矣。别再惊扰他们。", "The dead have passed. Do not disturb them further.");
            Add("seecorpse", "又一位未能等到明天的人。", "Another who did not live to see tomorrow.");
            Add("seecorpsedesensitized", "尸体……吾已见过太多，可仍不愿习惯。", "A corpse... I have seen too many, and still refuse to grow used to it.");
            Add("seecorpsesuicidal", "死亡在向吾低声招手……不，还不到时候。", "Death whispers to me... no. Not yet.");
            Add("steponglass", "碎玻璃在脚边作响。真是脆弱的造物。", "Broken glass crunches underfoot. What fragile things mortals make.");
            Add("loud", "这声音……连龙的耳朵也吃不消。", "That noise... too loud even for a dragon's ears.");
            Add("magicheal", "暖流游走周身……这便是凡人的术法么。", "A warm current courses through me... so this is mortal craft.");
            Add("seeGravel", "石碑上的名字已被风磨平。吾会记得它们。", "The names on these stones are worn away by wind. I will remember them.");
            Add("drillend", "钻探落幕。地底的回应，吾已听见。", "The drilling ends. I have heard what lies below.");
            Add("tradeemeet", "商人。汝所售之物，最好值这个价。", "Merchant. What thou sellest had better be worth it.");
            Add("endpodexamine", "这枚舱体……藏着离开此地的可能。", "This pod... it holds a chance to leave this place.");
            Add("ascententer", "上行之路已开。吾将踏阶而上。", "The way upward is open. I shall climb.");
            Add("cargo1", "……是久违的暖光。", "...At last, a familiar warm light.");
            Add("cargo2", "吾来此处，并非只为见证奇迹。", "I did not come here merely to witness a miracle.");
            Add("cargoimpale", "这根刺……困不住龙裔的意志。", "This spike... it cannot pin down a dragonkin's will.");
            Add("cargoimpale2", "唔……想用钢铁束缚吾？", "Hmph... thou wouldst bind me with steel?");
            Add("cargoimpale3", "龙血不会白白流在异乡。", "Dragon blood will not be shed for nothing in a foreign land.");
            Add("labenter", "人以造物自居……此处便是他们的巢穴。", "Mortals fancy themselves creators... this is their nest.");
            Add("labcommentcalm", "安静得很。可越安静的地方，越藏着獠牙。", "Quiet. But the quietest places hide the sharpest fangs.");
            Add("labcommentcombat", "警报响了。汝等造物，也配阻拦吾？", "The alarm sounds. What creation of yours could stop me?");
            Add("labresponse", "……原来如此。汝等一直在等吾开口。", "...So that is how it is. You have been waiting for me to speak.");
            Add("labshoot", "枪口已经抬起。那就别怪吾不留情。", "The barrels are raised. Then do not blame me for showing no mercy.");
            Add("labthink1", "这些器械……在重写生命的边界。", "These instruments... they are rewriting the bounds of life.");
            Add("labthink2", "若创造者自己也不明白造物之心，又谈何创造？", "If creators do not understand their own creations' hearts, what right have they to create?");
            Add("labthink2chip", "这枚芯片……汝等究竟想让它替谁思考？", "This chip... whose thoughts did you truly want it to carry?");
            Add("swingresponse", "吾之爪，不只是用来掘土的。", "These claws were not made for digging alone.");
            Add("watchlike", "这枚怀表倒有意思……它也在等时间答复。", "An interesting pocket watch... it too waits for time's answer.");
            Add("endlessloop0", "又是这一层……循环在低语。", "This layer again... the loop whispers.");
            Add("endlessloop1", "台阶无尽，吾之步伐亦无尽。", "Endless stairs, and so too are my steps.");
            Add("endlessloop2", "熟悉的风，熟悉的黑暗……", "A familiar wind, a familiar dark...");
            Add("endlessloop3", "连龙也会厌倦无休止的重复。", "Even a dragon grows weary of endless repetition.");
            Add("endlessloopdefault", "往下走。答案总在更深处。", "Downward. Answers always lie deeper.");
            Add("wwmr", "这条路，吾会记得。", "I will remember this path.");
            Add("wwmrwrongway", "走错了……也罢，回头便是。", "The wrong way... no matter, I shall turn back.");
            return list;
        }

        private static List<CharacterDialogueLine> BuildPauseQuotes()
        {
            var list = new List<CharacterDialogueLine>();
            void Add(string key, string zh, string en) => list.Add(new CharacterDialogueLine { Key = key, Chinese = new List<string> { SpeechZh(zh) }, English = new List<string> { SpeechEn(en) } });
            Add("normal", "停步并非畏途，只为听清心底的龙吟。", "I pause not from fear, but to hear the dragon's song within.");
            Add("labescape", "造物正从巢中走出……汝等，可曾想好如何迎接？", "The creation walks out of its nest... have you prepared to meet it?");
            Add("cargoembedded", "怀中的舱体仍在搏动。吾不会把它交给任何人。", "The pod at my breast still pulses. I will yield it to no one.");
            Add("combat", "利爪已醒。让吾看看，谁先退却。", "My claws are awake. Let us see who yields first.");
            Add("combatelder", "古龙的低吼……正合吾意。", "An elder's growl... exactly what I was hoping for.");
            Add("dying", "死并不陌生。只是吾尚有未竟之愿。", "Death is no stranger. Yet I still have a wish unfulfilled.");
            Add("happy", "此刻的暖意，值得龙裔暂时收起獠牙。", "A warmth like this is worth sheathing my fangs for a while.");
            Add("depressed", "沉默吧。龙也有不愿被听见的叹息。", "Be still. Even a dragon has sighs it would rather not be heard.");
            return list;
        }

        private static Dictionary<string, LocalizedText> BuildTalkReplacements()
        {
            return new Dictionary<string, LocalizedText>(StringComparer.Ordinal)
            {
                { "..!", new LocalizedText("……！", "...!") },
                { "..?", new LocalizedText("……？", "...?") },
                { "...", new LocalizedText("……", "...") },
                { "AAAHHHHHH!!!", new LocalizedText("吼————！！！", "ROOOAAAR——!!!") }
            };
        }

        /// <summary>In-game spoken lines omit the final full stop; question/exclamation marks and ellipses stay.</summary>
        private static string SpeechZh(string text)
        {
            return !string.IsNullOrEmpty(text) && text.EndsWith("。", StringComparison.Ordinal) ? text.Substring(0, text.Length - 1) : text;
        }

        /// <summary>English spoken lines omit a single final period; ellipses ("...") and other punctuation stay.</summary>
        private static string SpeechEn(string text)
        {
            return !string.IsNullOrEmpty(text) && text.EndsWith(".", StringComparison.Ordinal) && !text.EndsWith("...", StringComparison.Ordinal)
                ? text.Substring(0, text.Length - 1)
                : text;
        }

        private static Sprite LoadPortrait()
        {
            try
            {
                var sprite = AssetLoader.LoadEmbeddedSprite("DDEN.LoongNovaCharacter.assets.portrait.png", 100f, typeof(Content).Assembly);
                if (sprite == null) Traits.Log?.LogWarning("[DDEN.LoongNovaCharacter] embedded portrait.png could not be loaded; gallery will use the template portrait.");
                return sprite;
            }
            catch (Exception ex)
            {
                Traits.Log?.LogWarning("[DDEN.LoongNovaCharacter] portrait load failed: " + ex.GetBaseException().Message);
                return null;
            }
        }
    }
}
