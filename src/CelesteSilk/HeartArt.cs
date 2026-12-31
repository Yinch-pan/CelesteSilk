using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace CelesteSilk
{
    internal sealed class HeartArt
    {
        const string Prefix="CelesteSilk.BlueHeart.";
        internal static readonly bool Available=typeof(HeartArt).Assembly.GetManifestResourceInfo(Prefix+"00.rgba")!=null;
        readonly List<Object> assets=new();
        GameObject root=null!;
        AudioSource source=null!;
        AudioClip beat=null!,bump=null!,collect=null!;
        readonly Sprite[] spin=new Sprite[14],white=new Sprite[14];
        readonly Texture2D[] card=new Texture2D[11];
        Texture2D snow=null!;
        Texture2D poem=null!,side=null!;
        SpriteRenderer heart=null!,light=null!,wave=null!,shine=null!;
        Sprite orb=null!,dot=null!;
        Texture2D bloom=null!;
        readonly SpriteRenderer[] dust=new SpriteRenderer[10],glow=new SpriteRenderer[10];
        readonly Vector2[] direction=new Vector2[10];
        readonly float[] delay=new float[10],duration=new float[10],speed=new float[10],bend=new float[10];
        int frame;
        bool ending;
        static readonly Color Ice=new Color(.55f,.78f,.98f);
        internal bool Active=>root!=null&&root.activeInHierarchy;

        static Stream Data(string name)=>typeof(HeartArt).Assembly.GetManifestResourceStream(Prefix+name)
            ??throw new InvalidDataException("Missing heart resource "+name);
        T Track<T>(T value) where T:Object { assets.Add(value); return value; }
        Texture2D Texture(string name,int width,int height=0)
        {
            if(height==0) height=width;
            using var reader=new BinaryReader(Data(name+".rgba"));
            int length=width*height*4;
            if(reader.BaseStream.Length!=length) throw new InvalidDataException(name);
            var tex=Track(new Texture2D(width,height,TextureFormat.RGBA32,false));
            tex.filterMode=width<=20?FilterMode.Point:FilterMode.Bilinear;
            tex.wrapMode=TextureWrapMode.Clamp;
            tex.LoadRawTextureData(reader.ReadBytes(length));
            tex.Apply(false,true);
            return tex;
        }
        Sprite Icon(Texture2D tex)=>Track(Sprite.Create(tex,new Rect(0,0,tex.width,tex.height),
            new Vector2(.5f,.5f),tex.width,0,SpriteMeshType.FullRect));
        public void Create(Runtime r)
        {
            for(int i=0;i<spin.Length;i++)
            {
                string index=i.ToString("00");
                spin[i]=Icon(Texture(index,20));
                white[i]=Icon(Texture("white"+index,20));
                if(i<card.Length) card[i]=Texture("spin"+index,240);
            }
            snow=Texture("snow",256);
            // Fixed title 雪灵山, pre-rendered to avoid IMGUI fallback glyphs.
            poem=Texture("summit-title",129,64);
            side=Texture("poemside",64);
            orb=Icon(Texture("orb",16));
            var pixel=Track(new Texture2D(1,1));
            pixel.SetPixel(0,0,Color.white); pixel.Apply();
            dot=Icon(pixel);
            bloom=Track(new Texture2D(128,128,TextureFormat.RGBA32,false));
            for(int i=0;i<128;i++) for(int j=0;j<128;j++)
            {
                float d=new Vector2(i-63.5f,j-63.5f).magnitude/64;
                bloom.SetPixel(i,j,new Color(1,1,1,Mathf.Pow(Mathf.Max(0,1-d),2.5f)));
            }
            bloom.Apply(false,true);
            var halo=Icon(bloom);
            beat=Track(PcmWave.Read(Data("pulse.wav"),"Heart pulse"));
            bump=Track(PcmWave.Read(Data("bounce.wav"),"Heart bounce"));
            collect=Track(PcmWave.Read(Data("blue_get.wav"),"Blue heart"));
            root=new GameObject("Summit Blue Heart");
            source=root.AddComponent<AudioSource>();
            source.playOnAwake=false;
            var mixer=r.Hero.GetComponent<AudioSource>();
            if(mixer!=null) source.outputAudioMixerGroup=mixer.outputAudioMixerGroup;
            var actor=r.Hero.AnimCtrl.animator.GetComponent<MeshRenderer>();
            SpriteRenderer Make(Sprite sprite,int order)
            {
                var obj=new GameObject("Heart light"){layer=actor.gameObject.layer};
                obj.transform.SetParent(root.transform,false);
                var s=obj.AddComponent<SpriteRenderer>();
                s.sprite=sprite; s.sortingLayerID=actor.sortingLayerID;
                s.sortingOrder=actor.sortingOrder+order;
                return s;
            }
            light=Make(halo,2); heart=Make(spin[0],4); shine=Make(white[0],5);
            var tex=Track(new Texture2D(128,128,TextureFormat.RGBA32,false));
            for(int i=0;i<128;i++) for(int j=0;j<128;j++)
            {
                float d=new Vector2(i-63.5f,j-63.5f).magnitude;
                tex.SetPixel(i,j,new Color(1,1,1,Mathf.Clamp01(1-Mathf.Abs(d-61)*.45f)));
            }
            tex.Apply(false,true);
            wave=Make(Icon(tex),3);
            for(int i=0;i<dust.Length;i++) { dust[i]=Make(dot,5); glow[i]=Make(halo,3); }
        }
        static void Draw(SpriteRenderer s,Color color,float alpha,float size,Vector2 offset=default,float rotation=0,float aspect=1)
        {
            s.enabled=alpha>.001f;
            if(!s.enabled) return;
            color.a=Mathf.Clamp01(alpha);
            s.color=color;
            var t=s.transform;
            t.localScale=new Vector3(size,size*aspect,1);
            t.localPosition=offset;
            t.localRotation=Quaternion.Euler(0,0,rotation);
        }
        static Vector2 Unit(float a)=>new Vector2(Mathf.Cos(a),Mathf.Sin(a));
        internal void Beat(float gain) { if(gain>0) source.PlayOneShot(beat,gain); }
        internal void Bump(float gain) => source.PlayOneShot(bump,gain);
        internal void Idle(Vector2 center,float age,float bounce,Vector2 push,float scale)
        {
            root.transform.position=new Vector3(center.x,center.y,-.2f);
            float phase=age%2.3f;
            frame=Mathf.Clamp((int)(phase*10)-9,0,13);
            heart.sprite=spin[frame];
            float elapsed=.8f-bounce;
            var offset=(Vector2.down*(Mathf.Sin(age*2)*2)+push*(10*bounce*Mathf.Sin(elapsed*4*Mathf.PI)))*scale;
            float t=Mathf.Min(elapsed,phase);
            float pulse=age<2.3f&&bounce<=0?0:Mathf.Max(0,1-t*2)*Mathf.Sin(8*Mathf.PI*t);
            Draw(light,new Color(.5f,1,1),.75f,82*scale,offset);
            Draw(heart,Color.white,1,20*scale*(1+.25f*pulse),offset);
            shine.enabled=false;
            Draw(wave,Ice,age<2.3f?0:.25f*(1-phase/.35f),2*scale*Mathf.Lerp(8,48,phase/.35f));
            for(int i=0;i<dust.Length;i++)
            {
                float q=(age+i*.1f)%1;
                float a=i*2.4f+Mathf.Floor(age+i*.1f)*1.23f;
                var drift=Unit(Mathf.PI*.5f+.69f*Mathf.Sin(a))*(5+5*Mathf.Abs(Mathf.Cos(a)));
                var origin=new Vector2(Mathf.Sin(a*3),Mathf.Cos(a*5))*8;
                Draw(dust[i],(int)(q*12)%2==0?Ice:Color.white,Mathf.Sin(q*Mathf.PI),scale,(origin+drift*q)*scale);
                glow[i].enabled=false;
            }
        }
        internal void Collect(float gain)
        {
            source.Stop(); source.clip=collect; source.volume=gain; source.Play();
            var rng=new System.Random();
            float Next()=> (float)rng.NextDouble();
            for(int i=0;i<dust.Length;i++)
            {
                delay[i]=.7f+.3f*Next(); duration[i]=.3f+.25f*Next();
                speed[i]=80+40*Next(); bend[i]=(.05f+.45f*Next())*(Next()<.5f?-1:1);
                direction[i]=Unit(2*Mathf.PI*Next());
                dust[i].enabled=false; dust[i].sprite=orb;
            }
            shine.sprite=white[frame];
            Draw(shine,Color.white,1,heart.transform.localScale.x,heart.transform.localPosition);
        }
        // The recorded event has a sustained section before its release.
        internal void ReleaseSound()
        {
            ending=true;
            if(!source.isPlaying) return;
            // Let the release tail finish after the half-second overlay fade.
            var tail=new GameObject("Blue heart release");
            var audio=tail.AddComponent<AudioSource>();
            audio.outputAudioMixerGroup=source.outputAudioMixerGroup;
            audio.volume=source.volume;
            source.Stop();
            audio.clip=collect;
            audio.time=4f;
            audio.Play();
            assets.Remove(collect);
            Object.Destroy(tail,collect.length-4f+.1f);
            Object.Destroy(collect,collect.length-4f+.2f);
        }
        internal void Burst(float age,Vector2 hero,float scale)
        {
            if(age<.2f) return;
            if(!ending&&source.isPlaying&&source.time>=3.94f) source.time=3.35f;
            light.enabled=heart.enabled=shine.enabled=wave.enabled=false;
            float t=age-.2f;
            for(int i=0;i<dust.Length;i++)
            {
                var dir=direction[i];
                float dt=Mathf.Min(t,Mathf.Min(delay[i],speed[i]/120));
                Vector2 start=dir*((speed[i]-60*dt)*dt*scale);
                float u=Mathf.Clamp01((t-delay[i])/duration[i]);
                float k=u*u*u;
                Vector2 d=hero-start,curve=new Vector2(-d.y,d.x)*bend[i];
                var position=start+k*d+2*k*(1-k)*curve;
                if(u>0) dir=d+2*(1-2*k)*curve;
                float stretch=u>0?Mathf.Min(k,1-k)*2*d.magnitude/scale:Mathf.Max(0,speed[i]-120*t);
                float w=Mathf.Min(2,.5f+.02f*stretch),h=Mathf.Max(.05f,.5f-.004f*stretch);
                Draw(dust[i],Color.white,1-k,16*scale*w,position,Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg,h/w);
                Draw(glow[i],Ice,.7f*(1-k),32*scale,position);
            }
        }
        internal void Overlay(float age,float fade)
        {
            if(age<.2f) return;
            var old=GUI.color;
            var matrix=GUI.matrix;
            try
            {
                var screen=new Rect(0,0,Screen.width,Screen.height);
                float t=age-.2f;
                float alpha=fade<0?1:Mathf.Pow(Mathf.Clamp01(1-2*fade),3);
                GUI.color=new Color(.015f,.035f,.09f,alpha*Mathf.Lerp(.28f,.91f,t/2));
                GUI.DrawTexture(screen,Texture2D.whiteTexture);
                GUI.color=new Color(1,1,1,Mathf.Clamp01(1-t*3.5f));
                GUI.DrawTexture(screen,Texture2D.whiteTexture);
                if(t<2) return;
                t-=2;
                alpha*=1-Mathf.Pow(1-Mathf.Clamp01(t),3);
                Vector2 middle=screen.center;
                float f=Screen.height/1080f;
                for(int i=0;i<80;i++)
                {
                    float a=i*2.39996f,cycle=(i*.618f+t/(.5f+.5f*((i*.73f)%1)))%1;
                    float dist=Mathf.Cos(cycle*1.5707963f);
                    var pos=middle+Unit(a)*(dist*1920*f);
                    var size=new Vector2(256*(3-2*dist),64*(.25f+.75f*dist))*f;
                    GUI.color=new Color(Ice.r,Ice.g,Ice.b,alpha*dist);
                    GUIUtility.RotateAroundPivot(a*Mathf.Rad2Deg,pos);
                    GUI.DrawTexture(new Rect(pos-size*.5f,size),snow);
                    GUI.matrix=matrix;
                }
                Rect Center(float size)=>new Rect(middle-Vector2.one*size*.5f,Vector2.one*size);
                GUI.color=new Color(.3f,.75f,1,alpha*.72f);
                GUI.DrawTexture(Center(780*f),bloom);
                GUI.color=new Color(1,1,1,alpha*.6f);
                GUI.DrawTexture(Center(240*f),card[Mathf.Max(0,(int)(t/.08f)%20-9)]);
                DrawPoem(middle,Mathf.Min(f,Screen.width/680f),alpha);
            }
            finally { GUI.color=old; GUI.matrix=matrix; }
        }
        void DrawPoem(Vector2 middle,float scale,float alpha)
        {
            var size=new Vector2(poem.width,poem.height)*(1.5f*scale);
            var mark=Vector2.one*(64*scale);
            var gap=Vector2.right*(size.x*.5f+mark.x);
            void Pass(Vector2 offset)
            {
                var center=middle+offset;
                GUI.DrawTexture(new Rect(center-size*.5f,size),poem);
                GUI.DrawTexture(new Rect(center-gap-mark*.5f,mark),side);
                GUI.DrawTexture(new Rect(center+gap-mark*.5f,mark),side);
            }
            GUI.color=new Color(0,0,0,alpha);
            var outline=2*scale;
            Pass(Vector2.left*outline);
            Pass(Vector2.right*outline);
            Pass(Vector2.up*outline);
            Pass(Vector2.down*outline);
            GUI.color=new Color(Ice.r,Ice.g,Ice.b,alpha);
            Pass(Vector2.zero);
        }
        internal void Dispose()
        {
            if(root!=null) Object.Destroy(root);
            foreach(var obj in assets) if(obj!=null) Object.Destroy(obj);
            assets.Clear();
        }
    }
}
