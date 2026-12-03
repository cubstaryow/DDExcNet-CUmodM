using System.Text;
using DDEN.LoongNova;

internal static class MaintenancePlanPreview
{
    internal static void Write(string path)
    {
        var samples=Enumerable.Range(0,512).Select(RelicPlan.Maintenance).ToArray();
        var representatives=samples
            .GroupBy(p=>p.Rooms.Count).ToDictionary(g=>g.Key,g=>g.First());
        var plans=new[]{6,10,15}.Select(count=>representatives[count]).ToArray();
        const int scale=6,margin=28,top=142;
        int panelWidth=plans.Max(p=>p.Width)*scale+36,footer=top+plans.Max(p=>p.Height)*scale+25,height=footer+100;
        int width=margin*2+panelWidth*plans.Length;
        var svg=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}'>");
        svg.Append("<style>text{font-family:'Microsoft YaHei','Segoe UI',sans-serif;fill:#e4edf5} .note{fill:#acbac8}</style>");
        svg.Append($"<rect width='{width}' height='{height}' fill='#101820'/>");
        svg.Append("<text x='28' y='37' font-size='25'>龙域遗留检修站 · 测试布局</text>");
        svg.Append("<text x='28' y='65' font-size='14' class='note'>侧视 · 同一比例 · 下方来自实际生成代码；背景配色与实体符号为示意，不是游戏截图。</text>");
        var names=new Dictionary<string,string>{{"core","核心控制舱"},{"medical","医疗舱"},{"stores","储备仓"},{"canteen","生活舱"},{"engineering","工程舱"},{"archive","档案舱"},{"reactor","能源舱"}};
        var colors=new Dictionary<string,string>{{"core","#514339"},{"medical","#344e43"},{"stores","#354450"},{"canteen","#51473d"},{"engineering","#4b4235"},{"archive","#374559"},{"reactor","#3c514e"}};
        for(int p=0;p<plans.Length;p++)
        {
            var plan=plans[p];int left=margin+p*panelWidth;
            svg.Append($"<text x='{left}' y='103' font-size='18'>种子 {plan.Seed} · {plan.Width} × {plan.Height} 格</text>");
            int resources=plan.Entities.Count(e=>e.Id is "medcrate" or "foodbox" or "containercrate" or "rechargingstation");
            svg.Append($"<text x='{left}' y='126' font-size='12' class='note'>{plan.Rooms.Count} 个功能舱 · {resources} 处环境物资／设施 · 通路净高 8 格</text>");
            for(int y=0;y<plan.Height;y++)for(int x=0;x<plan.Width;x++)
            {
                ushort tile=plan.At(x,y);if(tile==RelicPlan.Keep)continue;
                string color=tile==0?"#23333d":tile==7?"#72c4ce":"#8b9aa5";
                if(tile==0)
                {
                    var room=plan.Rooms.FirstOrDefault(r=>x>=r.X&&x<r.X+r.Width&&y>=r.Y&&y<r.Y+r.Height);
                    if(room!=null&&colors.TryGetValue(room.Name,out var roomColor))color=roomColor;
                }
                svg.Append($"<rect x='{left+x*scale}' y='{top+(plan.Height-1-y)*scale}' width='{scale}' height='{scale}' fill='{color}' stroke='#12202a' stroke-width='{(tile==0?"0.15":"0.6")}'/>");
            }
            foreach(var room in plan.Rooms)
            {
                int rx=left+room.X*scale,ry=top+(plan.Height-room.Y-room.Height)*scale;
                string accent=room.Name=="medical"?"#86bb96":room.Name=="core"||room.Name=="engineering"?"#d79e60":"#8fadb9";
                svg.Append($"<path d='M{rx+4} {ry+8} H{rx+room.Width*scale-4}' stroke='{accent}' stroke-width='2'/>");
                svg.Append($"<text x='{rx+room.Width*scale/2}' y='{ry+31}' text-anchor='middle' font-size='11'>{names.GetValueOrDefault(room.Name,room.Name)}</text>");
                if(room.Damaged)svg.Append($"<text x='{rx+room.Width*scale/2}' y='{ry+45}' text-anchor='middle' font-size='10' class='note'>局部破损</text>");
            }
            foreach(var e in plan.Entities)
            {
                int x=left+e.X*scale+scale/2,y=top+(plan.Height-e.Y)*scale;
                if(e.Id=="ladder")
                {
                    int a=y-(int)(e.LadderHeight*scale/2),b=y+(int)(e.LadderHeight*scale/2);
                    svg.Append($"<path d='M{x-4} {a} V{b} M{x+4} {a} V{b}' stroke='#b1c2c8' stroke-width='1.5'/>");
                    for(int step=a;step<b;step+=7)svg.Append($"<path d='M{x-4} {step} H{x+4}' stroke='#b1c2c8' stroke-width='1'/>");
                }
                else if(e.Id=="LifePodLight")
                    svg.Append($"<rect x='{x-4}' y='{y-7}' width='8' height='4' fill='#ffe4a0'/>");
                else
                {
                    string marker=e.Id==RelicPlan.BeaconId?"核":e.Id=="rechargingstation"?"电":e.Id=="medcrate"?"医":e.Id=="foodbox"?"食":"物";
                    string fill=e.Id==RelicPlan.BeaconId?"#d49b54":e.Id=="rechargingstation"?"#c3b779":e.Id=="medcrate"?"#82b897":"#8aa8b5";
                    svg.Append($"<rect x='{x-12}' y='{y-22}' width='24' height='22' fill='#1a242b' stroke='{fill}' stroke-width='2'/>");
                    svg.Append($"<text x='{x}' y='{y-6}' text-anchor='middle' font-size='12'>{marker}</text>");
                }
            }
            int entryX=left+plan.EntryX*scale+scale/2,entryY=top+(plan.Height-plan.EntryY)*scale;
            svg.Append($"<circle cx='{entryX}' cy='{entryY-7}' r='4' fill='#ffffff'/>");
        }
        svg.Append($"<text x='28' y='{footer}' font-size='13'>核：回收终端　电：充电站　医／食／物：原版奖励箱　白点：入口　暖黄小灯：固定顶灯</text>");
        svg.Append($"<text x='28' y='{footer+27}' font-size='13' class='note'>核心奖励仍通过权限卡／扳手兑换；这里的箱子仅是各功能舱的环境物资。</text>");
        svg.Append($"<text x='28' y='{footer+55}' font-size='14'>测试命令：dden-maintenance {string.Join(" ／ ",plans.Select(p=>p.Seed))}</text>");
        svg.Append($"<text x='28' y='{footer+79}' font-size='12' class='note'>仅手动测试；不同种子改变模块数量、真实连通结构、横纵外形与破损。实体标记不代表完整碰撞尺寸。</text></svg>");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path,svg.ToString());
        Console.WriteLine("Wrote maintenance layouts: "+Path.GetFullPath(path)+"; seeds="+string.Join(",",plans.Select(p=>p.Seed)));
        string Range(Func<RelicPlan,int> value)=>samples.Min(value)+".."+samples.Max(value);
        int Resources(RelicPlan p)=>p.Entities.Count(e=>e.Id is "medcrate" or "foodbox" or "containercrate" or "rechargingstation");
        Console.WriteLine("512-seed ranges: width="+Range(p=>p.Width)+", height="+Range(p=>p.Height)
            +", footprint="+Range(p=>p.Footprint.Count)+", rooms="+Range(p=>p.Rooms.Count)+", entities="+Range(p=>p.Entities.Count)
            +", resources="+Range(Resources)+", lights="+Range(p=>p.Entities.Count(e=>e.Id=="LifePodLight"))
            +", loops="+Range(p=>p.MaintenanceLoopCount)+", canonical topologies="+samples.Select(MaintenancePlanChecks.Topology).Distinct().Count());
        foreach(var plan in plans)Console.WriteLine("Preview seed="+plan.Seed+": "+plan.Width+"x"+plan.Height
            +", rooms="+plan.Rooms.Count+", resources="+Resources(plan)+", entities="+plan.Entities.Count+", loops="+plan.MaintenanceLoopCount);
    }
}
