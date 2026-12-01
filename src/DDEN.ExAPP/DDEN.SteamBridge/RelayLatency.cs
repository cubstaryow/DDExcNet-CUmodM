using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json;
namespace DDEN.SteamBridge
{
    internal sealed class RelayLatency
    {
        public long UtcTicks;
        public Dictionary<ulong,int> Samples;
        internal static void Write(string folder, Dictionary<ulong,int> samples)
        {
            string path=Path.Combine(folder,"latency.json"), temp=path+".tmp";
            File.WriteAllText(temp,JsonConvert.SerializeObject(new RelayLatency {UtcTicks=DateTime.UtcNow.Ticks,Samples=samples}));
            if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        }
        internal static Dictionary<ulong,int> Read(string folder)
        {
            string path=Path.Combine(folder,"latency.json");
            if(!File.Exists(path)) return new Dictionary<ulong,int>();
            using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            if(file.Length>16384) throw new IOException("Latency file too large");
            using var reader=new StreamReader(file);
            var data=JsonConvert.DeserializeObject<RelayLatency>(reader.ReadToEnd());
            if(data?.Samples==null || data.Samples.Count>16 || DateTime.UtcNow.Ticks-data.UtcTicks>TimeSpan.FromSeconds(6).Ticks || data.UtcTicks>DateTime.UtcNow.AddSeconds(2).Ticks) return new Dictionary<ulong,int>();
            var result=new Dictionary<ulong,int>();
            foreach(var pair in data.Samples) if(pair.Key!=0 && pair.Value>=0 && pair.Value<=60000) result[pair.Key]=pair.Value;
            return result;
        }
    }
}
