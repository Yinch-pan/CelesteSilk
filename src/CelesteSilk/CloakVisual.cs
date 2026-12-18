using UnityEngine;

namespace CelesteSilk
{
    // The native sprite shader can rotate hue without tinting white or black.
    // Use a private material so flash, lighting and atlas switches still work
    // and no shared hero or inventory asset is changed.
    internal sealed class CloakVisual
    {
        static readonly int Hue=Shader.PropertyToID("_HueShift");
        Material? tinted,source;
        MeshRenderer? target;
        internal static float Shift(Runtime r) =>
            !Plugin.Instance!.CloakColors.Value||r.Motor.MaxDashes==0?0:
            r.Motor.Dashes==0?.59f:r.Motor.Dashes==2?-.085f:0;

        internal void Draw(Runtime r)
        {
            float shift=Shift(r);
            if(!r.ShowResources||r.Pose.CloakOff||shift==0)
            { Restore(); return; }
            var next=r.Pose.CurrentRenderer;
            if(target!=next||next==null||next.sharedMaterial!=tinted)
            {
                Restore();
                if(next==null) return;
                var mat=next.sharedMaterial;
                if(mat==null||!mat.HasProperty(Hue)) return;
                if(tinted==null||tinted.shader!=mat.shader)
                {
                    if(tinted!=null) Object.Destroy(tinted);
                    tinted=new Material(mat);
                }
                else tinted.CopyPropertiesFromMaterial(mat);
                tinted.EnableKeyword("CAN_HUESHIFT");
                tinted.SetFloat("_CanHueShift",1);
                source=mat;
                target=next;
                target.sharedMaterial=tinted;
            }
            if(tinted!.GetFloat(Hue)!=shift) tinted.SetFloat(Hue,shift);
        }

        internal void Restore()
        {
            // tk2d may already have selected a different animation atlas.
            if(target!=null&&target.sharedMaterial==tinted) target.sharedMaterial=source;
            target=null;
            source=null;
        }
        internal void Dispose()
        {
            Restore();
            if(tinted!=null) Object.Destroy(tinted);
        }
    }
}
