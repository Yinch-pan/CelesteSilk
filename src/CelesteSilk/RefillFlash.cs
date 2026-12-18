using UnityEngine;

namespace CelesteSilk
{
    internal static class DashCrystal
    {
        internal static readonly Color Light=new Color(.42f,1,.53f);
        internal static readonly Color Shade=new Color(.045f,.72f,.27f);
        internal static readonly Color Rim=new Color(.81f,1,.83f);
    }

    // One rising crystal per successful silk purchase, independent of the HUD.
    internal sealed class RefillFlash
    {
        const float Duration=.26f;
        SpriteRenderer? crystal;
        Sprite? sprite;
        float end;
        int charge;

        internal void Play(int restored)
        {
            charge=restored;
            end=Time.time+Duration;
        }

        internal float GemScale(int slot) =>
            slot==charge ? 1+.32f*Mathf.Clamp01((end-Time.time)/Duration) : 1;

        static Sprite MakeCrystal()
        {
            const int size=128;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                float u=(x+.5f)/64-1,v=(y+.5f)/64-1;
                float d=1.38f*Mathf.Abs(u)+Mathf.Abs(v);
                float glow=Mathf.Clamp01(1-u*u-v*v);
                var color=new Color(.18f,1,.38f,.56f*glow*glow);
                // Echo the HUD diamond, with a bright facet and two silk glints.
                if(d<.54f) color=d>.47f?new Color(.025f,.28f,.13f):
                    Mathf.Abs(u*v)<.006f?Color.white:d>.38f?DashCrystal.Rim:
                    v>.7f*u?DashCrystal.Light:DashCrystal.Shade;
                float a=Mathf.Abs(Mathf.Abs(u)-.59f),b=Mathf.Abs(v-.17f*Mathf.Sign(u));
                if(Mathf.Sqrt(a/.17f)+Mathf.Sqrt(b/.29f)<1) color=Color.white;
                pixels[y*size+x]=color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),size,0,SpriteMeshType.FullRect);
        }

        internal void Draw(Runtime r)
        {
            if(charge==0) return;
            float t=1-Mathf.Clamp01((end-Time.time)/Duration);
            if(t>=1) { Hide(); return; }
            var hero=r.Pose.CurrentRenderer;
            var scale=r.Hero.transform.lossyScale;
            if(Mathf.Abs(scale.x)<.001f||Mathf.Abs(scale.y)<.001f) { Hide(); return; }
            if(crystal==null)
            {
                var obj=new GameObject("Summit silk refill"){layer=hero.gameObject.layer};
                obj.transform.SetParent(r.Hero.transform,false);
                crystal=obj.AddComponent<SpriteRenderer>();
                crystal.sprite=sprite??=MakeCrystal();
            }
            crystal.sortingLayerID=hero.sortingLayerID;
            crystal.sortingOrder=hero.sortingOrder+3;
            var m=r.Motor;
            float lift=1-(1-t)*(1-t);
            crystal.transform.position=new Vector3(m.X*r.Scale,(m.Y+m.Height)*r.Scale+
                (5+3*lift)*r.BodyUnit,r.Hero.transform.position.z-.03f);
            float size=(10-2*lift)*r.BodyUnit;
            crystal.transform.localScale=new Vector3(size/Mathf.Abs(scale.x),size/Mathf.Abs(scale.y),1);
            crystal.color=new Color(1,1,1,Mathf.Clamp01((1-t)*1.8f));
            crystal.enabled=true;
        }
        internal void Hide()
        {
            charge=0;
            if(crystal!=null) crystal.enabled=false;
        }
        internal void Dispose()
        {
            if(crystal!=null) Object.Destroy(crystal.gameObject);
            if(sprite!=null) { Object.Destroy(sprite.texture); Object.Destroy(sprite); }
        }
    }
}
