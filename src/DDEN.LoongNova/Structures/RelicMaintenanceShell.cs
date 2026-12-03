using System;
using System.Collections;
using System.Collections.Generic;
using DDEN.Shared;
using UnityEngine;
using UnityEngine.Events;

namespace DDEN.LoongNova
{
    // Native chunk-change events maintain a bounded visual mask, not another terrain simulation.
    public sealed class RelicMaintenanceShell : MonoBehaviour
    {
        private WorldGeneration _world;
        private RelicInteriorTemplate _plan;
        private object _blocks;
        private Texture2D _texture;
        private Sprite _sprite;
        private Color32[] _original,_pixels;
        private bool[] _visible;
        private readonly List<UnityEvent> _events=new List<UnityEvent>(4);
        private UnityAction _changed;
        private bool _queued;

        internal static void Attach(GameObject root,WorldGeneration world,RelicInteriorTemplate template)
        {
            var child=new GameObject("Maintenance armor shell");child.transform.SetParent(root.transform,false);
            var shell=child.AddComponent<RelicMaintenanceShell>();
            try {shell.Initialize(world,template);}
            catch {Destroy(child);throw;}
        }
        private void Initialize(WorldGeneration world,RelicInteriorTemplate plan)
        {
            _world=world;_plan=plan;_blocks=Reflect.GetInstance(world,"worldBlocks");
            int width=plan.Width*RelicMaintenanceArt.Scale,height=plan.Height*RelicMaintenanceArt.Scale;
            _original=RelicMaintenanceShellArt.Paint(plan);_pixels=(Color32[])_original.Clone();
            _visible=new bool[plan.Foreground.Length];
            for(int i=0;i<_visible.Length;i++)_visible[i]=plan.Foreground[i]==6;
            _texture=new Texture2D(width,height,TextureFormat.RGBA32,false)
                {name="Relay armor shell",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            // A client may receive the manifest before its native terrain chunk. Hide unavailable cells
            // now but retain the original pixels so a later ChunkUpdated event restores the armor.
            if(Current())RefreshMask(false);
            else {Array.Clear(_pixels,0,_pixels.Length);Array.Clear(_visible,0,_visible.Length);}
            _texture.SetPixels32(_pixels);_texture.Apply(false,false);
            _sprite=Sprite.Create(_texture,new Rect(0,0,width,height),Vector2.zero,RelicMaintenanceArt.Scale);
            var renderer=gameObject.AddComponent<SpriteRenderer>();renderer.sharedMaterial=world.defaultMat;
            renderer.sprite=_sprite;renderer.color=Color.white;
            // Native terrain uses 1000. Only its exact solid cells are covered, never an actor's open space.
            renderer.sortingOrder=1001;
            _changed=Changed;
            if(world.ChunkUpdated==null){renderer.enabled=false;return;}
            var min=world.BlockToChunkPos(new Vector2Int(plan.X,plan.Y));
            var max=world.BlockToChunkPos(new Vector2Int(plan.X+plan.Width-1,plan.Y+plan.Height-1));
            for(int cy=min.y;cy<=max.y;cy++)for(int cx=min.x;cx<=max.x;cx++)
            {
                var evt=world.ChunkUpdated[cx,cy];if(evt==null)continue;
                evt.AddListener(_changed);_events.Add(evt);
            }
            // Prefer the normal terrain appearance if there is no native change event to keep us honest.
            renderer.enabled=_events.Count!=0;
        }
        private void Changed()
        {
            if(_queued||!isActiveAndEnabled)return;
            _queued=true;StartCoroutine(RefreshNextFrame());
        }
        private IEnumerator RefreshNextFrame()
        {
            yield return null;
            _queued=false;
            if(Current())RefreshMask(true);
        }
        private bool Current()=>_world!=null&&_world==WorldGeneration.world&&_world.worldExists&&!_world.generatingWorld
            &&_world.biomeDepth==_plan.Layer&&ReferenceEquals(_blocks,Reflect.GetInstance(_world,"worldBlocks"));
        private void RefreshMask(bool upload)
        {
            if(!Current())return;
            bool dirty=false;
            for(int i=0;i<_visible.Length;i++)
            {
                if(_plan.Foreground[i]!=6)continue;
                int x=i%_plan.Width,y=i/_plan.Width;
                bool visible=_world.GetBlock(new Vector2Int(_plan.X+x,_plan.Y+y))==6;
                if(visible==_visible[i])continue;
                _visible[i]=visible;dirty=true;
                RelicMaintenanceShellArt.SetCellVisibility(_pixels,_original,_plan.Width*RelicMaintenanceArt.Scale,x,y,visible);
            }
            if(dirty&&upload){_texture.SetPixels32(_pixels);_texture.Apply(false,false);}
        }
        private void OnDestroy()
        {
            foreach(var evt in _events)evt.RemoveListener(_changed);
            _events.Clear();
            if(_sprite!=null)Destroy(_sprite);if(_texture!=null)Destroy(_texture);
        }
    }
}
