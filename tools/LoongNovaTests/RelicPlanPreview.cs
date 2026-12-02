using System.Globalization;
using System.Text;
using System.Security;
using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class RelicPlanPreview
{
    internal static void Write(string path)
    {
        var plan = new RelicPlan(JObject.Parse(File.ReadAllText("src/DDEN.LoongNova/Structures/relay-rooms.json")), 17);
        const int scale = 8, left = 40, top = 105;
        int width = plan.Width * scale + 80, height = plan.Height * scale + 210;
        var svg = new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}'>");
        svg.Append("<style>text{font-family:'Microsoft YaHei',sans-serif;fill:#e4edf5} .small{font-size:12px}</style>");
        svg.Append($"<rect width='{width}' height='{height}' fill='#101821'/><text x='40' y='38' font-size='24'>龙域遗留中继站 · 布局示例</text><text x='40' y='65' font-size='14'>种子 17 ｜ {plan.Width} × {plan.Height} 格 ｜ {plan.Floors} 层 ｜ 示意图，非游戏截图</text>");
        var names = new Dictionary<string,string> { ["medical"]="医疗区",["stores"]="仓储区",["canteen"]="食堂",["engineering"]="工程维护区",["archive"]="档案区",["core"]="中继核心" };
        foreach (var room in plan.Rooms)
        {
            int x = left + room.X * scale, y = top + (plan.Height - room.Y - 17) * scale;
            svg.Append($"<rect x='{x}' y='{y}' width='{room.Width*scale}' height='{17*scale}' fill='{(room.Name=="core"?"#3a2d20":"#1c2b36")}'/>");
            svg.Append($"<text x='{x+room.Width*scale/2}' y='{y+70}' text-anchor='middle' font-size='17'>{names[room.Name]}</text>");
        }
        for (int y = 0; y < plan.Height; y++) for (int x = 0; x < plan.Width; x++)
        {
            ushort tile = plan.At(x,y);
            if (tile == 0) continue;
            string color = tile == 7 ? "#71cedc" : tile == 6 ? "#6f8397" : "#485b6b";
            svg.Append($"<rect x='{left+x*scale}' y='{top+(plan.Height-1-y)*scale}' width='8' height='8' fill='{color}' stroke='#263642' stroke-width='.4'/>");
        }
        foreach (var entity in plan.Entities)
        {
            int x = left + entity.X * scale + 4;
            int floor = top + (plan.Height - entity.Floor - 1) * scale;
            if (entity.Id == "ladder")
            {
                int y = top + 4 * scale, end = top + (plan.Height - 3) * scale;
                svg.Append($"<path d='M{x-5} {y} V{end} M{x+5} {y} V{end}' stroke='#9acbc7' stroke-width='2'/>");
                for (int step = y; step < end; step += 8) svg.Append($"<path d='M{x-5} {step} H{x+5}' stroke='#9acbc7' stroke-width='2'/>");
            }
            else if (entity.Id == "lightbulb")
                svg.Append($"<circle cx='{x}' cy='{top+(plan.Height-entity.Y)*scale}' r='3' fill='#ffe8a6'/>");
            else
            {
                string color = entity.Id == RelicPlan.BeaconId ? "#ffa940" : entity.Id == DisposableSupplyRules.Id ? "#ffc46e" : entity.Id == "medcrate" ? "#8be4b0" : "#93bce3";
                string label = entity.Id == RelicPlan.BeaconId ? "定位终端" : entity.Id == DisposableSupplyRules.Id ? "测试奖励" : entity.Id == "rechargingstation" ? "充电站" : "原版物资箱";
                svg.Append($"<rect x='{x-8}' y='{floor-15}' width='16' height='14' rx='2' fill='{color}'/><text class='small' x='{x}' y='{floor-23}' text-anchor='middle'>{SecurityElement.Escape(label)}</text>");
            }
        }
        int bottom = height - 70;
        svg.Append($"<text x='40' y='{bottom}' font-size='14'>双梯井贯通各层 · 左右底层入口 · 房间顺序、宽度、楼层数及装饰朝向随种子变化</text>");
        svg.Append($"<text x='40' y='{bottom+26}' font-size='13'>测试命令：dden-relic 17　／　护目镜指引：同层 1000m 内已同步的定位终端</text></svg>");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path,svg.ToString());
        Console.WriteLine("Wrote relay layout: " + Path.GetFullPath(path));
    }
}
