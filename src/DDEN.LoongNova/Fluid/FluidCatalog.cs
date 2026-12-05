namespace DDEN.LoongNova
{
    /// <summary>
    /// 多槽流体容器的稳定身份与数值。槽位共享一份总容量；液体本身仍是原版 LiquidStack，
    /// 所以合成侧（RecipeItem 逐栈匹配、逐栈扣减）不需要任何额外代码。
    /// </summary>
    internal static class FluidCatalog
    {
        internal const string Id = "dden.loongnova.fluid-carrier";
        internal const string Key = "fluidCarrier";
        internal const string Channel = "dden.loongnova.fluid.v1";
        /// <summary>选中槽在物品自定义数据里的键（随 CCL itemRuntime 进存档）。</summary>
        internal const string SlotKey = "fluidSelected";

        /// <summary>共享总容量（mL）。</summary>
        internal const float Capacity = 5000f;

        /// <summary>空罐/满罐重量（u）。原版 totalWeight 的空值硬编码为 0.1，这里单独给曲线。</summary>
        internal const float EmptyWeight = 0.5f;
        internal const float FullWeight = 4.5f;

        /// <summary>
        /// 世界尺寸相对原版水罐的倍数。贴图 16px 宽、原版 waterjug 10px 宽，
        /// 取 1.6 即“1 像素 = 原版 1 像素”的密度（不做非整数倍缩放）；换图尺寸时按 新宽/10 调整此值。
        /// </summary>
        internal const float WorldWidthScale = 1.6f;

        /// <summary>最多同时存在的液体种类数（= 槽位数）。</summary>
        internal const int MaxSlots = 5;

        internal static bool IsCarrier(Item item) => item != null && item.id == Id;
    }
}
