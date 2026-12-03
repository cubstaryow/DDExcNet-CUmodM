using System;
using System.Collections;
using System.Collections.Generic;
using DDEN.Shared;
using UnityEngine;
using UnityEngine.Events;

namespace DDEN.LoongNova
{
    // A handful of native-chunk sprites avoid uploading the entire facility when one wall changes.
    public sealed class RelicMaintenanceShell : MonoBehaviour
    {
        private const int CellsPerFrame=512;
        private sealed class ChunkMask
        {
            internal RelicMaintenanceShellIndex Index;
            internal Texture2D Texture;
            internal Sprite Sprite;
            internal Color32[] Original,Pixels;
            internal bool[] Visible;
            internal UnityEvent Event;
            internal UnityAction Changed;
            internal int Cursor;
            internal bool Queued,Recheck,Dirty;
        }
        private WorldGeneration _world;
        private RelicInteriorTemplate _plan;
        private object _blocks;
        private readonly List<ChunkMask> _chunks=new List<ChunkMask>();
        private readonly Queue<ChunkMask> _pending=new Queue<ChunkMask>();
        private bool _scheduled;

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
            // If native change notifications are unavailable, keep the normal terrain appearance.
            if(world.ChunkUpdated==null)return;
            var original=RelicMaintenanceShellArt.Paint(plan);
            foreach(var index in RelicMaintenanceShellIndex.Build(plan,WorldGeneration.CHUNKSIZE))
            {
                if(index.ChunkX>=world.ChunkUpdated.GetLength(0)||index.ChunkY>=world.ChunkUpdated.GetLength(1))continue;
                var evt=world.ChunkUpdated[index.ChunkX,index.ChunkY];if(evt==null)continue;
                var chunk=new ChunkMask {Index=index,Event=evt};_chunks.Add(chunk);
                int width=index.Width*RelicMaintenanceArt.Scale,height=index.Height*RelicMaintenanceArt.Scale;
                chunk.Original=new Color32[width*height];
                for(int row=0;row<height;row++)
                    Array.Copy(original,(index.Y*RelicMaintenanceArt.Scale+row)*plan.Width*RelicMaintenanceArt.Scale
                        +index.X*RelicMaintenanceArt.Scale,chunk.Original,row*width,width);
                chunk.Pixels=(Color32[])chunk.Original.Clone();chunk.Visible=new bool[index.Cells.Count];
                for(int i=0;i<chunk.Visible.Length;i++)chunk.Visible[i]=true;
                if(Current())for(int i=0;i<index.Cells.Count;i++)RefreshCell(chunk,i);
                else {Array.Clear(chunk.Pixels,0,chunk.Pixels.Length);Array.Clear(chunk.Visible,0,chunk.Visible.Length);}
                chunk.Dirty=false;
                chunk.Texture=new Texture2D(width,height,TextureFormat.RGBA32,false)
                    {name="Relay armor chunk",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                chunk.Texture.SetPixels32(chunk.Pixels);chunk.Texture.Apply(false,false);
                // The native chunk may still be empty on a joining client. A tight alpha-derived mesh
                // would permanently omit armor that becomes visible after that chunk arrives.
                chunk.Sprite=Sprite.Create(chunk.Texture,new Rect(0,0,width,height),Vector2.zero,RelicMaintenanceArt.Scale,0,SpriteMeshType.FullRect);
                var surface=new GameObject("Armor "+index.ChunkX+","+index.ChunkY);
                surface.transform.SetParent(transform,false);surface.transform.localPosition=new Vector3(index.X,index.Y,0);
                var renderer=surface.AddComponent<SpriteRenderer>();renderer.sharedMaterial=world.defaultMat;
                renderer.sprite=chunk.Sprite;renderer.color=Color.white;
                // Native solid terrain is 1000. This only covers its exact cells, never open actor space.
                renderer.sortingOrder=1001;
                chunk.Changed=()=>Changed(chunk);evt.AddListener(chunk.Changed);
            }
        }
        private void Changed(ChunkMask chunk)
        {
            if(!isActiveAndEnabled)return;
            if(chunk.Queued)
            {
                // Before scanning starts, a duplicate notification is already covered. During a partial
                // scan, revisit once so a later change behind the cursor cannot leave obsolete armor.
                if(chunk.Cursor>0)chunk.Recheck=true;
                return;
            }
            chunk.Queued=true;_pending.Enqueue(chunk);
            if(_scheduled)return;
            _scheduled=true;StartCoroutine(RefreshQueued());
        }
        private IEnumerator RefreshQueued()
        {
            yield return null;
            while(_pending.Count!=0&&Current())
            {
                int remaining=CellsPerFrame;bool uploaded=false;
                while(_pending.Count!=0&&remaining>0&&!uploaded)
                {
                    var chunk=_pending.Peek();
                    while(chunk.Cursor<chunk.Index.Cells.Count&&remaining-->0)RefreshCell(chunk,chunk.Cursor++);
                    if(chunk.Cursor<chunk.Index.Cells.Count)break;
                    if(chunk.Dirty)
                    {
                        chunk.Texture.SetPixels32(chunk.Pixels);chunk.Texture.Apply(false,false);
                        chunk.Dirty=false;uploaded=true;
                    }
                    chunk.Cursor=0;
                    if(chunk.Recheck)chunk.Recheck=false;
                    else {_pending.Dequeue();chunk.Queued=false;}
                }
                if(_pending.Count!=0)yield return null;
            }
            // The parent service handles context replacement. Leave no stale work or polling alive.
            foreach(var chunk in _pending){chunk.Cursor=0;chunk.Queued=chunk.Recheck=false;}
            _pending.Clear();_scheduled=false;
        }
        private bool Current()=>_world!=null&&_world==WorldGeneration.world&&_world.worldExists&&!_world.generatingWorld
            &&_world.biomeDepth==_plan.Layer&&ReferenceEquals(_blocks,Reflect.GetInstance(_world,"worldBlocks"));
        private void RefreshCell(ChunkMask chunk,int cell)
        {
            int i=chunk.Index.Cells[cell],x=i%_plan.Width,y=i/_plan.Width;
            bool visible=_world.GetBlock(new Vector2Int(_plan.X+x,_plan.Y+y))==6;
            if(visible==chunk.Visible[cell])return;
            chunk.Visible[cell]=visible;chunk.Dirty=true;
            RelicMaintenanceShellArt.SetCellVisibility(chunk.Pixels,chunk.Original,chunk.Index.Width*RelicMaintenanceArt.Scale,
                x-chunk.Index.X,y-chunk.Index.Y,visible);
        }
        private void OnDestroy()
        {
            StopAllCoroutines();_pending.Clear();
            foreach(var chunk in _chunks)
            {
                if(chunk.Changed!=null)chunk.Event.RemoveListener(chunk.Changed);
                if(chunk.Sprite!=null)Destroy(chunk.Sprite);if(chunk.Texture!=null)Destroy(chunk.Texture);
            }
            _chunks.Clear();
        }
    }
}
