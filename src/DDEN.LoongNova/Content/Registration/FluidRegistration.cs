using System.Collections.Generic;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal static partial class Registration
    {
        /// <summary>
        /// 多槽流体容器：CCL 见到 capacity&gt;0 会自动挂 WaterContainerItem，
        /// 模板沿用原版 waterbottle（含液体填充视觉），这里只给数值和用途。
        /// 液体本身仍是原版 LiquidStack，所以「全部槽位参与合成」不需要额外代码。
        /// 刷新控制：DropPool.None + WorldSpawnPerChunk 0 + spawnFrequency 0（不进入常规箱子/商人池，仅可制作或从一次性补给箱获得）。
        /// </summary>
        internal static void RegisterFluid()
        {
            // 图标：Resources/images/fluid-carrier.png（16×16，重绘稿直接覆盖同名文件）。
            // 世界尺寸按 WorldWidthScale 放大：16px 图 × 原版水罐的每像素世界尺寸 = 1 像素对 1 像素，不缩放。
            var reference = Resources.Load<GameObject>("waterjug");
            var renderer = reference != null ? reference.GetComponent<SpriteRenderer>() : null;
            var native = renderer != null ? renderer.sprite : null;
            var sprite = LoadSprite("fluid-carrier.png", "waterjug", native,
                widthScale: FluidCatalog.WorldWidthScale, preserveFrame: true);
            // 内容物层：原版 WaterContainerItem 用 fillSprite + LiquidFillMaterial 按液位纵向裁剪、
            // 以液体平均色着色；CCL 的 CustomItemInfo.LiquidMask 就是往 fillSprite 上塞这张遮罩。
            // 遮罩与主图同尺寸同构图，只有视窗区域不透明，液体因此被裁在视窗内。
            var liquidMask = LoadSprite("fluid-carrier-mask.png", "waterjug", native,
                widthScale: FluidCatalog.WorldWidthScale, preserveFrame: true);
            var info = new CustomItemInfo
            {
                fullName = Text("fluidCarrierName"), description = Text("fluidCarrierDescription"),
                category = "water", tags = "canteen,belttool", weight = FluidCatalog.FullWeight, value = 20,
                // 原版按 slotRotation 摆放插槽内物品（Body.PickUpItem）。waterjug 的 -45° 只因为它是 onlyHoldInHands，
                // 我们的能进背包，用 0° 才不会在背上斜着。
                slotRotation = 0f, rec = new Recognition(4), usable = true, usableOnLimb = false,
                destroyAtZeroCondition = false, combineable = true, scaleWeightWithCondition = true,
                capacity = FluidCatalog.Capacity, autoFill = false,
                LiquidMask = liquidMask,
                defaultContents = new List<LiquidStack>(),
                useAction = (Body body, Item item) =>
                {
                    var container = item != null ? item.GetComponent<WaterContainerItem>() : null;
                    if (container != null) container.Drink(body);
                },
                DropPool = DropPool.None, WorldSpawnPerChunk = 0
            };
            ItemRegistry.Register(FluidCatalog.Id, (ItemInfo)info, sprite, 0);
        }

        /// <summary>追加在既有配方之后的制作路线（配方索引是存档身份，不能插队）。</summary>
        internal static void RegisterFluidRecipes()
        {
            // 水罐要求“不满”：原版 waterjug 默认满水，noMaxCondition 才匹配空/半空的罐子。
            var waterJug = new RecipeItem(0) { specific = true, specificId = "waterjug", noMaxCondition = true };
            AddRecipe(FluidCatalog.Id, new List<RecipeItem>
            {
                waterJug,
                Material(Registration.ComputeChipId), Material(Registration.ComputeChipId),
                Material(Registration.MatterId),
                Material(SpatialCatalog.MembraneId), Material(SpatialCatalog.MembraneId),
                Material("flexiglass"), Material("flexiglass"), Material("flexiglass"), Material("flexiglass"),
                Material("titaniumrod"),
                Tool(DragonQuality)
            }, 18);
        }
    }
}
