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
        const int scale=6,margin=28,top=160;
        int panelWidth=plans.Max(p=>p.Width)*scale+36,footer=top+plans.Max(p=>p.Height)*scale+25,height=footer+100;
        int width=margin*2+panelWidth*plans.Length;
        var svg=new StringBuilder($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='{height}' viewBox='0 0 {width} {height}'>");
        svg.Append("<style>text{font-family:'Microsoft YaHei','Segoe UI',sans-serif;fill:#e4edf5} .note{fill:#acbac8}</style>");
        svg.Append($"<rect width='{width}' height='{height}' fill='#101820'/>");
        svg.Append("<text x='28' y='37' font-size='25'>龙域遗留检修站 · 十字主干测试布局</text>");
        svg.Append("<text x='28' y='65' font-size='14' class='note'>侧视 · 同一比例 · 下方来自实际生成代码；背景配色与实体符号为示意，不是游戏截图。</text>");
        var names=new Dictionary<string,string>{{"core","核心控制舱"},{"medical","医疗舱"},{"stores","储备仓"},{"canteen","生活舱"},{"engineering","工程舱"},{"archive","档案舱"},{"reactor","能源舱"},{"ore","矿石舱"},{"capsule","密码胶囊舱"},{"trader","商人舱"},{"airdrop","空降补给舱"},{"rest","橡胶休息舱"}};
        var colors=new Dictionary<string,string>{{"core","#514339"},{"medical","#344e43"},{"stores","#354450"},{"canteen","#51473d"},{"engineering","#4b4235"},{"archive","#374559"},{"reactor","#3c514e"},{"ore","#4f4435"},{"capsule","#463952"},{"trader","#3e4d38"},{"airdrop","#384951"},{"rest","#3b4358"}};
        for(int p=0;p<plans.Length;p++)
        {
            var plan=plans[p];int left=margin+p*panelWidth;
            svg.Append($"<text x='{left}' y='103' font-size='18'>种子 {plan.Seed} · {plan.Width} × {plan.Height} 格</text>");
            int crates=Crates(plan);
            int chargers=plan.Entities.Count(e=>e.Id=="rechargingstation");
            svg.Append($"<text x='{left}' y='126' font-size='12' class='note'>{plan.Rooms.Count} 仓室 · {crates} 个物资箱 · {chargers} 个充电站</text>");
            svg.Append($"<text x='{left}' y='145' font-size='12' class='note'>{plan.Entities.Count(e=>e.Id=="dropcapsule")} 密码舱 · {plan.Entities.Count(e=>e.Id.StartsWith("trader"))} 商人 · {plan.Tiles.Count(t=>t is 3 or 34 or 35)} 矿物格</text>");
            for(int y=0;y<plan.Height;y++)for(int x=0;x<plan.Width;x++)
            {
                ushort tile=plan.At(x,y);if(tile==RelicPlan.Keep)continue;
                string color=tile switch{0=>"#23333d",7=>"#72c4ce",3=>"#766a59",34=>"#b77e4e",35=>"#bcc1c3",RelicPlan.Rubber=>"#3f7a86",_=>"#8b9aa5"};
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
                    string marker=e.Id==RelicPlan.BeaconId?"核":e.Id switch{"rechargingstation"=>"电","medcrate"=>"医","foodbox"=>"食","dropcapsule"=>"舱","lifepodchest"=>"空","trader1" or "trader2" or "trader3"=>"商",_=>"物"};
                    string fill=e.Id==RelicPlan.BeaconId?"#d49b54":e.Id=="rechargingstation"?"#c3b779":e.Id=="medcrate"?"#82b897":"#8aa8b5";
                    var size=MaintenancePlanChecks.FixtureSize(e);float wide=size.Width*scale,high=size.Height*scale,bottom=y-e.Elevation*scale;
                    svg.Append($"<rect x='{x-wide/2}' y='{bottom-high}' width='{wide}' height='{high}' fill='#1a242b' stroke='{fill}' stroke-width='1.5'/>");
                    svg.Append($"<text x='{x}' y='{bottom-2}' text-anchor='middle' font-size='{Math.Min(11,wide-2)}'>{marker}</text>");
                }
            }
            foreach(int entry in new[]{plan.MaintenanceEntranceLeft+1,plan.MaintenanceEntranceRight-1})
            {
                int entryX=left+entry*scale+scale/2,entryY=top+(plan.Height-plan.EntryY)*scale;
                svg.Append($"<circle cx='{entryX}' cy='{entryY-7}' r='3' fill='#ffffff'/>");
            }
        }
        svg.Append($"<text x='28' y='{footer}' font-size='13'>核：回收终端　电：充电站　医／食／物／空：原版奖励箱　舱：密码胶囊　商：商人　白点：双端六格门</text>");
        svg.Append($"<text x='28' y='{footer+27}' font-size='13' class='note'>核心奖励仍通过权限卡／扳手兑换；这里的箱子仅是各功能舱的环境物资。</text>");
        svg.Append($"<text x='28' y='{footer+55}' font-size='14'>测试命令：dden-maintenance {string.Join(" ／ ",plans.Select(p=>p.Seed))}</text>");
        svg.Append($"<text x='28' y='{footer+79}' font-size='12' class='note'>每层20%生成，最多一座；也可命令测试。梯子只在井内；箱体按原生占位与堆叠高度绘制，非游戏截图。</text></svg>");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path,svg.ToString());
        Console.WriteLine("Wrote maintenance layouts: "+Path.GetFullPath(path)+"; seeds="+string.Join(",",plans.Select(p=>p.Seed)));
        string Range(Func<RelicPlan,int> value)=>samples.Min(value)+".."+samples.Max(value);
        Console.WriteLine("512-seed ranges: width="+Range(p=>p.Width)+", height="+Range(p=>p.Height)
            +", footprint="+Range(p=>p.Footprint.Count)+", rooms="+Range(p=>p.Rooms.Count)+", entities="+Range(p=>p.Entities.Count)
            +", loot crates="+Range(Crates)+", charging stations="+Range(p=>p.Entities.Count(e=>e.Id=="rechargingstation"))
            +", ladder segments="+Range(p=>p.Entities.Count(e=>e.Id=="ladder"))+", lights="+Range(p=>p.Entities.Count(e=>e.Id=="LifePodLight"))
            +", capsules="+Range(p=>p.Entities.Count(e=>e.Id=="dropcapsule"))+", merchants="+Range(p=>p.Entities.Count(e=>e.Id.StartsWith("trader")))
            +", ore tiles="+Range(p=>p.Tiles.Count(t=>t is 3 or 34 or 35))
            +", canonical layouts="+samples.Select(MaintenancePlanChecks.Topology).Distinct().Count());
        foreach(var plan in plans)Console.WriteLine("Preview seed="+plan.Seed+": "+plan.Width+"x"+plan.Height
            +", rooms="+plan.Rooms.Count+", loot crates="+Crates(plan)+", charging stations="+plan.Entities.Count(e=>e.Id=="rechargingstation")
            +", ladder segments="+plan.Entities.Count(e=>e.Id=="ladder")+", entities="+plan.Entities.Count);
    }
    private static int Crates(RelicPlan plan)=>plan.Entities.Count(e=>e.Id is "medcrate" or "foodbox" or "containercrate" or "lifepodchest");
}
