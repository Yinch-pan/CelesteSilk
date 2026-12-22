using UnityEngine;

namespace CelesteSilk
{
    // The native air effect pivots at the hero. The ground burst has an
    // offset pivot, pinned in world space by KeepWorldPosition after launch.
    internal sealed class DashExhaust
    {
        Transform? effect;
        Camera? drawing;
        Vector3 offset, position;
        Quaternion rotation, turn;
        bool upward;

        internal void Begin(GameObject fx,int x,int y)
        {
            Clear();
            if(fx==null||!fx.activeSelf) return;
            effect=fx.transform;
            offset=effect.localPosition;
            Aim(x,y);
        }

        internal void Aim(float x,float y)
        {
            upward=y>0;
            if(upward) turn=Quaternion.Euler(0,0,x==0?-90f:-45f);
        }

        // Rotate only for the render pass. The game's animator and the next
        // dash always see the original transform, even during a fast redash.
        internal void Draw(Camera camera)
        {
            if(!upward||drawing!=null||effect==null||!effect.gameObject.activeInHierarchy||
               (camera.cullingMask&(1<<effect.gameObject.layer))==0) return;
            drawing=camera;
            position=effect.localPosition;
            rotation=effect.localRotation;
            effect.localPosition=position+(turn*offset-offset);
            effect.localRotation=turn;
        }

        internal void Restore(Camera camera)
        {
            if(drawing!=camera) return;
            if(effect!=null)
            {
                effect.localPosition=position;
                effect.localRotation=rotation;
            }
            drawing=null;
        }

        internal void Clear()
        {
            if(drawing!=null) Restore(drawing);
            effect=null;
            upward=false;
        }
    }
}
