using System;
using System.Reflection;
using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        /// <summary>
        /// 龙域武库的独立制作分栏（CCL 1.2 的 <c>CraftingTabRegistry</c>）。
        /// 旧版 CCL 或注册失败时退回原版“工具”分类，配方仍然可见，只是不分栏。
        /// </summary>
        internal static Recipes.RecipeCategory CraftingTab { get; private set; } = (Recipes.RecipeCategory)1;

        private static bool _craftingTabRegistered;

        private static void RegisterCraftingTab()
        {
            if (_craftingTabRegistered) return;
            _craftingTabRegistered = true;
            try
            {
                var type = Reflect.Type("CUCoreLib.Registries.CraftingTabRegistry");
                var register = type?.GetMethod("Register", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(string), typeof(Sprite), typeof(string), typeof(string) }, null);
                if (register == null) return;   // 旧版 CCL：沿用原版分类
                var icon = LoadSprite("dragon_cloud.png", "turbulentcrystalshard");
                if (register.Invoke(null, new object[] { "dden.loongnova", icon, Text("module"), Text("summary") })
                    is Recipes.RecipeCategory category)
                    CraftingTab = category;
            }
            catch (Exception error) { LoongNovaPlugin.Log.Warn("Crafting tab: " + error.GetBaseException().Message); }
        }
    }
}
