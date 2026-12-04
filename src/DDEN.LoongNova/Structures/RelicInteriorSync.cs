using System;
using System.Collections.Generic;
using DDEN.Shared;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace DDEN.LoongNova
{
    // Completion events plus CCL's join snapshot; no periodic station broadcasts or foreground replay.
    public sealed class RelicInteriorSync : MonoBehaviour
    {
        private const string Channel = "dden.loongnova.relic-layout.v1";
        private static RelicInteriorSync _instance;
        private readonly Dictionary<string,RelicInteriorTemplate> _templates=new Dictionary<string,RelicInteriorTemplate>();
        private readonly Dictionary<string,GameObject> _walls=new Dictionary<string,GameObject>();
        private WorldGeneration _world;
        private object _blocks,_connection;
        private int _layer;
        private bool _registered,_requested;
        private float _checkAt,_registerAt,_requestAt;
        private void Awake() { _instance=this; }

        private void Update()
        {
            if(Time.unscaledTime<_checkAt)return;_checkAt=Time.unscaledTime+0.5f;
            if(!_registered && Mp.CoreReady && Time.unscaledTime>=_registerAt)
            {
                _registerAt=Time.unscaledTime+2;
                _registered=Mp.RegisterClientHandler(Channel,data=>Receive(data,false))
                    && Mp.RegisterServerHandler(Channel+".get",data=>Capture())
                    && Mp.RegisterSyncModule(Channel,Capture,data=>Receive(data,true));
            }
            if(!Context())return;
            // A join snapshot may precede native world creation. Request once when that layer is actually ready.
            if(_registered && Mp.IsRunning && Mp.IsClient && !_requested && Time.unscaledTime>=_requestAt)
            {
                _requestAt=Time.unscaledTime+5;
                var requestWorld=_world;var requestBlocks=_blocks;var requestConnection=_connection;int requestLayer=_layer;
                Mp.RequestServer(Channel+".get",null,data=>
                {
                    // A response from a discarded map must not paint walls into a new map of the same biome.
                    if(!Context() || _world!=requestWorld || !ReferenceEquals(_blocks,requestBlocks)
                        || !ReferenceEquals(_connection,requestConnection) || _layer!=requestLayer)return;
                    Receive(data,true);
                });
            }
        }
        private bool Context()
        {
            var world=WorldGeneration.world;
            if(world==null || !world.worldExists || world.generatingWorld)return false;
            object blocks=Reflect.GetInstance(world,"worldBlocks"),connection=NetworkAccess.Connection;
            if(world==_world && ReferenceEquals(blocks,_blocks) && ReferenceEquals(connection,_connection) && world.biomeDepth==_layer)return true;
            Clear();_world=world;_blocks=blocks;_connection=connection;_layer=world.biomeDepth;_requested=false;_requestAt=0;
            return true;
        }
        internal static void CheckReady(WorldGeneration world)
        {
            var service=_instance;
            if(service==null || !service.Context() || service._world!=world || service._templates.Count>=32)
                throw new InvalidOperationException("Relay interior service is unavailable or the layer already contains 32 facilities");
        }
        internal static void MarkOccupied(WorldGeneration world,Action<int,int> mark)
        {
            var service=_instance;
            if(service==null || !service.Context() || service._world!=world)return;
            foreach(var template in service._templates.Values)
                for(int i=0;i<template.Foreground.Length;i++)
                    if(template.Foreground[i]!=RelicPlan.Keep)mark(template.X+i%template.Width,template.Y+i/template.Width);
        }
        internal static void Publish(WorldGeneration world,Vector2Int corner,RelicPlan plan)
        {
            CheckReady(world);
            var service=_instance;
            if(service==null || !service.Context() || service._world!=world || Mp.IsRunning&&!Mp.IsServer)
                throw new InvalidOperationException("Relay layout publication requires the current authoritative world");
            var template=new RelicInteriorTemplate { Id=Guid.NewGuid().ToString("N"),Layer=world.biomeDepth,X=corner.x,Y=corner.y,
                Width=plan.Width,Height=plan.Height,Seed=plan.Seed,Foreground=(ushort[])plan.Tiles.Clone(),Background=new ushort[plan.Tiles.Length] };
            foreach(int i in plan.Footprint)
            {
                int x=i%plan.Width,y=i/plan.Width;
                bool opening=plan.Tiles[i]==0 && (x==0||y==0||x==plan.Width-1||y==plan.Height-1
                    ||plan.At(x-1,y)==RelicPlan.Keep||plan.At(x+1,y)==RelicPlan.Keep||plan.At(x,y-1)==RelicPlan.Keep||plan.At(x,y+1)==RelicPlan.Keep);
                if(!opening && plan.Tiles[i]!=7)template.Background[i]=6;
            }
            foreach(var room in plan.Rooms)
            {
                var roomData=new JObject { ["name"]=room.Name,["x"]=room.X,["y"]=room.Y,
                    ["width"]=room.Width,["height"]=room.Height,["damaged"]=room.Damaged };
                if(plan.IsMaintenance) {roomData["style"]="maintenance";roomData["mirrored"]=plan.Mirrored;}
                template.Rooms.Add(roomData);
            }
            foreach(var entity in plan.Entities)template.Entities.Add(new JObject { ["id"]=entity.Id,["x"]=entity.X,["y"]=entity.Y,
                ["support"]=entity.Floor,["ladderHeight"]=entity.LadderHeight,
                ["elevation"]=entity.Elevation,["rotation"]=entity.Rotation });
            if(!RelicInteriorTemplate.TryRead(template.Pack(),out _))throw new InvalidOperationException("Invalid completed relay template");
            service.Apply(template);
            if(Mp.IsRunning)Mp.Broadcast(Channel,service.Packet(new JArray(template.Pack())));
        }
        private JObject Packet(JArray templates) => new JObject { ["layer"]=_layer,["mapWidth"]=(int)_world.width,
            ["mapHeight"]=(int)_world.height,["templates"]=templates };
        private JObject Capture()
        {
            if(!Context() || Mp.IsRunning&&!Mp.IsServer)return new JObject();
            var templates=new JArray();foreach(var template in _templates.Values)templates.Add(template.Pack());
            return Packet(templates);
        }
        private void Receive(JToken packet,bool snapshot)
        {
            if(!Mp.IsRunning || !Mp.IsClient || !Context() || !(packet is JObject)
                || packet.Value<int>("layer")!=_layer || packet.Value<int>("mapWidth")!=(int)_world.width
                || packet.Value<int>("mapHeight")!=(int)_world.height || !(packet["templates"] is JArray incoming) || incoming.Count>32)return;
            // Merge a snapshot: an older join response must not delete a newer completion event.
            foreach(var entry in incoming)
            {
                if(!RelicInteriorTemplate.TryRead(entry,out var template) || template.Layer!=_layer
                    || (long)template.X+template.Width>_world.width || (long)template.Y+template.Height>_world.height
                    || _templates.ContainsKey(template.Id))continue;
                Apply(template);
            }
            if(snapshot)_requested=true;
        }
        private void Apply(RelicInteriorTemplate template)
        {
            if(_templates.Count>=32)throw new InvalidOperationException("Relay layout limit for this layer reached");
            var root=new GameObject("LoongNova relay interior");
            try
            {
                root.transform.SetParent(_world.worldGrid.transform,false);
                root.transform.position=(Vector3)_world.BlockToWorldPos(new Vector2Int(template.X,template.Y))-new Vector3(0.5f,0.5f,0);
                var map=root.AddComponent<Tilemap>();var renderer=root.AddComponent<TilemapRenderer>();
                renderer.sharedMaterial=_world.defaultMat;renderer.sortingOrder=-998;map.color=_world.GetBackgroundColor();
                var cells=new List<Vector3Int>();var tiles=new List<TileBase>();
                for(int i=0;i<template.Background.Length;i++)
                {
                    ushort id=template.Background[i];if(id==0||id>=_world.tiles.Length)continue;
                    cells.Add(new Vector3Int(i%template.Width,i/template.Width,0));tiles.Add(_world.tiles[id]);
                }
                map.SetTiles(cells.ToArray(),tiles.ToArray());
                // Local per-cell tint only: restrained panel bands, no extra entities, lights or network updates.
                foreach(var entry in template.Rooms)
                {
                    if(!(entry is JObject room))continue;
                    if(room.Value<string>("style")=="maintenance")continue;
                    int x=room.Value<int>("x"),y=room.Value<int>("y"),w=room.Value<int>("width"),h=room.Value<int>("height");
                    Color accent;
                    switch(room.Value<string>("name"))
                    {
                        case "core": accent=new Color(0.92f,0.79f,0.60f);break;
                        case "medical": accent=new Color(0.70f,0.88f,0.77f);break;
                        case "engineering": accent=new Color(0.87f,0.77f,0.64f);break;
                        case "archive": accent=new Color(0.73f,0.80f,0.91f);break;
                        default: accent=new Color(0.78f,0.85f,0.88f);break;
                    }
                    for(int yy=Math.Max(0,y);yy<Math.Min(template.Height,y+h);yy++)
                    for(int xx=Math.Max(0,x);xx<Math.Min(template.Width,x+w);xx++)
                    {
                        var cell=new Vector3Int(xx,yy,0);
                        float shade=yy==y?0.62f:yy==y+h-1?0.76f:(xx-x)%4==0?0.82f:1;
                        map.SetTileFlags(cell,TileFlags.None);
                        map.SetColor(cell,new Color(accent.r*shade,accent.g*shade,accent.b*shade,1));
                    }
                }
                RelicMaintenanceDecor.Attach(root,_world,template);
                _templates.Add(template.Id,template);_walls.Add(template.Id,root);
            }
            catch { Destroy(root);throw; }
        }
        internal static void RefreshColors(WorldGeneration world)
        {
            if(_instance==null||_instance._world!=world)return;
            foreach(var root in _instance._walls.Values)if(root!=null)
            {
                root.GetComponent<Tilemap>().color=world.GetBackgroundColor();
                root.GetComponentInChildren<RelicMaintenanceDecor>()?.RefreshColor(world.GetBackgroundColor());
            }
        }
        private void Clear()
        {
            foreach(var root in _walls.Values)if(root!=null)Destroy(root);
            _walls.Clear();_templates.Clear();
        }
        private void OnDestroy() { Clear();if(_instance==this)_instance=null; }
    }
    [HarmonyPatch(typeof(WorldGeneration),nameof(WorldGeneration.UpdateAllBackgroundColors))]
    internal static class RelicInteriorColors
    {
        [HarmonyPostfix] private static void Updated(WorldGeneration __instance) => RelicInteriorSync.RefreshColors(__instance);
    }
}
