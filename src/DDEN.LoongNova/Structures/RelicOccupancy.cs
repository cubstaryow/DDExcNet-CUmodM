using UnityEngine;

namespace DDEN.LoongNova
{
    internal sealed class RelicOccupancy
    {
        private readonly WorldGeneration _world;
        private readonly bool[,] _blocked;
        internal RelicOccupancy(WorldGeneration world) { _world=world;_blocked=new bool[world.width,world.height]; }
        internal bool Blocked(int x,int y) => _blocked[x,y];
        internal void MarkCell(int x,int y)
        {
            if(x>=0&&y>=0&&x<_blocked.GetLength(0)&&y<_blocked.GetLength(1))_blocked[x,y]=true;
        }
        internal void Observe(Component component)
        {
            if(component==null || component.gameObject.scene!=_world.gameObject.scene) return;
            if(component is BuildingEntity beacon && beacon.id==RelicPlan.BeaconId && !RelicBeacon.IsWorldInstance(beacon,_world)) return;
            var bounds=new Bounds(component.transform.position,Vector3.one*2);bool any=false;
            foreach(var collider in component.GetComponentsInChildren<Collider2D>(true))
            {
                // Sensor ranges are not occupied architecture. Sleeping colliders may have empty bounds.
                if(collider==null||collider.isTrigger||collider.bounds.size.sqrMagnitude<0.001f) continue;
                if(!any) {bounds=collider.bounds;any=true;} else bounds.Encapsulate(collider.bounds);
            }
            if(!any)
                foreach(var sprite in component.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if(sprite==null||sprite.bounds.size.sqrMagnitude<0.001f) continue;
                    if(!any) {bounds=sprite.bounds;any=true;} else bounds.Encapsulate(sprite.bounds);
                }
            bounds.Expand(2);Mark(_world.WorldToBlockPos(bounds.min),_world.WorldToBlockPos(bounds.max));
            if(component is BuildingEntity building && (building.requireGround||building.GetComponent<StalactiteDropper>()!=null))
                Mark(building.blockPlacedOn-Vector2Int.one,building.blockPlacedOn+Vector2Int.one);
        }
        private void Mark(Vector2Int min,Vector2Int max)
        {
            for(int y=Mathf.Max(0,min.y);y<=Mathf.Min((int)_world.height-1,max.y);y++)
            for(int x=Mathf.Max(0,min.x);x<=Mathf.Min((int)_world.width-1,max.x);x++) _blocked[x,y]=true;
        }
    }
}
