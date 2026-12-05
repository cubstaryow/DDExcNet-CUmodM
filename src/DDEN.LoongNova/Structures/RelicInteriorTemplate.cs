using System;
using Newtonsoft.Json.Linq;

namespace DDEN.LoongNova
{
    // An authoritative manifest, not a seed that guests must reroll with their local templates.
    internal sealed class RelicInteriorTemplate
    {
        internal const int MaximumWidth = 128, MaximumHeight = 96;
        internal const int MaximumRooms = 15, MaximumEntities = 128;
        internal string Id;
        internal bool IsMaintenance;
        internal int Layer, X, Y, Width, Height, Seed;
        internal ushort[] Foreground, Background;
        internal JArray Rooms = new JArray(), Entities = new JArray();

        internal JObject Pack() => new JObject
        {
            ["schema"] = 1, ["id"] = Id, ["layer"] = Layer, ["x"] = X, ["y"] = Y,
            ["width"] = Width, ["height"] = Height, ["seed"] = Seed,
            ["kind"] = IsMaintenance ? "maintenance" : "relay",
            ["foreground"] = Encode(Foreground), ["background"] = Encode(Background),
            ["rooms"] = Rooms.DeepClone(), ["entities"] = Entities.DeepClone()
        };
        internal static bool TryRead(JToken token, out RelicInteriorTemplate result)
        {
            result = null;
            try
            {
                if (!(token is JObject) || token.Value<int>("schema") != 1) return false;
                int width = token.Value<int>("width"), height = token.Value<int>("height");
                string id = token.Value<string>("id");
                if (!Guid.TryParseExact(id,"N",out _) || width < 3 || width > MaximumWidth || height < 3 || height > MaximumHeight) return false;
                int x = token.Value<int>("x"), y = token.Value<int>("y");
                if (x < 0 || y < 0 || x > 100000 || y > 100000) return false;
                var fg = Decode(token.Value<string>("foreground"),width * height);
                var bg = Decode(token.Value<string>("background"),width * height);
                if (fg == null || bg == null || !(token["rooms"] is JArray rooms) || rooms.Count > MaximumRooms
                    || !(token["entities"] is JArray entities) || entities.Count > MaximumEntities) return false;
                for (int i = 0; i < fg.Length; i++)
                    if ((fg[i] != 0 && fg[i] != 3 && fg[i] != 6 && fg[i] != 7 && fg[i] != RelicPlan.Rubber && fg[i] != 34 && fg[i] != 35 && fg[i] != ushort.MaxValue)
                        || (bg[i] != 0 && bg[i] != 6 && bg[i] != 7) || fg[i] == ushort.MaxValue && bg[i] != 0) return false;
                string kind=token.Value<string>("kind");
                if(kind!=null && kind!="maintenance" && kind!="relay")return false;
                bool maintenance=kind=="maintenance";
                // Older manifests used the room art style as the only facility discriminator.
                if(kind==null)foreach(var room in rooms)
                    if(room is JObject && room.Value<string>("style")=="maintenance") {maintenance=true;break;}
                result = new RelicInteriorTemplate { Id=id, IsMaintenance=maintenance, Layer=token.Value<int>("layer"), X=x,Y=y,Width=width,Height=height,
                    Seed=token.Value<int>("seed"), Foreground=fg,Background=bg,Rooms=(JArray)rooms.DeepClone(),Entities=(JArray)entities.DeepClone() };
                return true;
            }
            catch (Exception error) when (error is FormatException || error is InvalidCastException || error is ArgumentException || error is OverflowException)
            { return false; }
        }
        private static string Encode(ushort[] cells)
        {
            var bytes=new byte[cells.Length*2];
            for(int i=0;i<cells.Length;i++){bytes[i*2]=(byte)cells[i];bytes[i*2+1]=(byte)(cells[i]>>8);}
            return Convert.ToBase64String(bytes);
        }
        private static ushort[] Decode(string value,int count)
        {
            if(value==null || value.Length!=((count*2+2)/3)*4)return null;
            var bytes=Convert.FromBase64String(value);if(bytes.Length!=count*2)return null;
            var cells=new ushort[count];
            for(int i=0;i<count;i++)cells[i]=(ushort)(bytes[i*2]|bytes[i*2+1]<<8);
            return cells;
        }
    }
}
