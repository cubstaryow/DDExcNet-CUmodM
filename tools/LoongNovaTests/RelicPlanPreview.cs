using System.Text;
using DDEN.LoongNova;
using Newtonsoft.Json.Linq;

internal static class RelicPlanPreview
{
    internal static void Write(string path)
    {
        var templates=JObject.Parse(File.ReadAllText("src/DDEN.LoongNova/Modules/World/Structures/relay-rooms.json"));
        var plans=new[]{17,42,83}.Select(seed=>new RelicPlan(templates,seed)).ToArray();
        const int scale=8,panelWidth=420,margin=32,top=138;
        int width=margin*2+panelWidth*plans.Length,height=440;
        var svg=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}'>");
        svg.Append("<style>text{font-family:'Microsoft YaHei',sans-serif;fill:#e4edf5}</style>");
        svg.Append($"<rect width='{width}' height='{height}' fill='#101821'/>");
        svg.Append("<text x='32' y='36' font-size='24'>龙域遗留中继站 · 紧凑模块实例</text>");
        svg.Append("<text x='32' y='64' font-size='14'>同一比例展示三次生成：只有核心必出，功能舱、通路连接、破损与入口位置随种子变化。</text>");
        var names=new Dictionary<string,string>{{"core","中继核心"},{"medical","医疗舱"},{"stores","物资仓"},{"canteen","生活舱"},{"engineering","工程舱"},{"archive","档案舱"}};
        for(int p=0;p<plans.Length;p++)
        {
            var plan=plans[p];int left=margin+p*panelWidth;
            svg.Append($"<text x='{left}' y='100' font-size='17'>种子 {plan.Seed} · {plan.Width} × {plan.Height} 格</text>");
            svg.Append($"<text x='{left}' y='122' font-size='12'>{plan.Rooms.Count} 个舱室 · 净高 8 格 · 通风旁路 {plan.VentCount}</text>");
            for(int y=0;y<plan.Height;y++)
            for(int x=0;x<plan.Width;)
            {
                ushort tile=plan.At(x,y);int end=x+1;
                while(end<plan.Width&&plan.At(end,y)==tile)end++;
                if(tile!=RelicPlan.Keep)
                {
                    string color=tile==0?"#293e4b":tile==7?"#71cedc":"#7d91a4";
                    svg.Append($"<rect x='{left+x*scale}' y='{top+(plan.Height-1-y)*scale}' width='{(end-x)*scale}' height='{scale}' fill='{color}'/>");
                }
                x=end;
            }
            foreach(var e in plan.Entities)
            {
                int x=left+e.X*scale+scale/2,y=top+(plan.Height-e.Y)*scale;
                if(e.Id=="ladder")
                {
                    int a=y-(int)(e.LadderHeight*scale/2),b=y+(int)(e.LadderHeight*scale/2);
                    svg.Append($"<path d='M{x-3} {a} V{b} M{x+3} {a} V{b}' stroke='#8caeb8' stroke-width='1'/>");
                    for(int step=a;step<b;step+=8)svg.Append($"<path d='M{x-3} {step} H{x+3}' stroke='#8caeb8' stroke-width='1'/>");
                }
                else if(e.Id=="LifePodLight")
                    svg.Append($"<circle cx='{x}' cy='{y-4}' r='3' fill='#ffe8a6'/>");
                else if(e.Id==RelicPlan.BeaconId)
                {
                    svg.Append($"<rect x='{x-9}' y='{y-8}' width='18' height='16' fill='#d79c51'/>");
                    svg.Append($"<rect x='{x-6}' y='{y-5}' width='12' height='8' fill='#222b2d'/>");
                    svg.Append($"<path d='M{x-4} {y-2} H{x+3}' stroke='#9feaaf' stroke-width='2'/>");
                }
                else
                {
                    svg.Append($"<rect x='{x-6}' y='{y-12}' width='12' height='11' fill='#8be4b0'/>");
                }
            }
            foreach(var room in plan.Rooms)
            {
                int x=left+(room.X+room.Width/2)*scale,y=top+(plan.Height-room.Y-room.Height/2)*scale;
                svg.Append($"<text x='{x}' y='{y+(room.Name=="core"?15:-5)}' text-anchor='middle' font-size='12'>{names[room.Name]}</text>");
                if(room.Damaged)svg.Append($"<text x='{x}' y='{y+11}' text-anchor='middle' font-size='10'>破损舱室</text>");
            }
            int entryX=left+plan.EntryX*scale+scale/2,entryY=top+(plan.Height-plan.EntryY)*scale;
            svg.Append($"<circle cx='{entryX}' cy='{entryY-4}' r='2' fill='#f4f7ff'/>");
        }
        svg.Append("<text x='32' y='369' font-size='13'>金色：壁挂核心终端　绿色：原版物资箱或充电站　暖黄：固定顶灯　深色区域：保留原地形</text>");
        svg.Append("<text x='32' y='394' font-size='13'>短连廊与局部梯段连接舱室；不存在横贯整站的空大厅或几十格高的中央梯井。</text>");
        svg.Append("<text x='32' y='420' font-size='13'>测试：dden-relic 17 / 42 / 83　｜　以上为代码实际布局预览，并非游戏截图。</text></svg>");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path,svg.ToString());
        Console.WriteLine("Wrote relay layouts: "+Path.GetFullPath(path));
    }
}
