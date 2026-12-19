using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using CelesteSilk;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PeakVisitor
{
    [BepInPlugin("yinch.peakvisitor","Peak Visitor","1.1.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        const string Room="Peak_02";
        const int Side=32, Frames=4, Fps=10;
        // The ground stays put even when the toll bench itself is inactive.
        // The map seller and her conversation triggers occupy the left side.
        static readonly Vector3 Feet=new Vector3(69.2f,7f,.02f);
        readonly Sprite[] frames=new Sprite[Frames];
        Texture2D? atlas;
        AudioClip? laugh;
        SpriteRenderer? actor;
        AudioSource? voice;
        ConfigEntry<float> volume=null!;
        bool paused;
        float clock;

        // Keep existing overrides, but a clean installation only needs the DLL.
        Stream OpenAsset(string localName,string resource)
        {
            var path=Path.Combine(Path.GetDirectoryName(Info.Location)!,"Granny",localName);
            if(File.Exists(path)) return File.OpenRead(path);
            return typeof(Plugin).Assembly.GetManifestResourceStream("PeakVisitor."+resource)
                ?? throw new FileNotFoundException("Missing visitor asset: "+resource);
        }

        void Awake()
        {
            volume=Config.Bind("Audio","Volume",.65f,new ConfigDescription(
                "Laugh volume near the bench. Zero keeps only the animation.",new AcceptableValueRange<float>(0,1)));
            try
            {
                using var file=OpenAsset("Laugh.rgba","Visitor.rgba");
                const int size=Side*Side*4*Frames;
                if(file.Length!=size) throw new InvalidDataException("Unexpected frame size.");
                using var reader=new BinaryReader(file);
                var bytes=reader.ReadBytes(size);
                atlas=new Texture2D(Side,Side*Frames,TextureFormat.RGBA32,false)
                    {filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                atlas.LoadRawTextureData(bytes);
                atlas.Apply(false,true);
                for(int i=0;i<Frames;i++)
                    frames[i]=Sprite.Create(atlas,new Rect(0,Side*i,Side,Side),new Vector2(.5f,0),8f,0,SpriteMeshType.FullRect);
            }
            catch(Exception ex) { Logger.LogWarning("Visitor unavailable. "+ex.Message); return; }
            try
            {
                using var file=OpenAsset("Laugh.wav","Laugh.wav");
                laugh=PcmWave.Read(file,"Visitor laugh",4f);
            }
            catch(Exception ex) { Logger.LogWarning("Visitor will be silent. "+ex.Message); }
            SceneManager.activeSceneChanged+=Changed;
            Changed(default,SceneManager.GetActiveScene());
        }

        void Changed(Scene previous,Scene current)
        {
            Remove();
            if(current.name!=Room) return;
            var obj=new GameObject("Peak Visitor");
            obj.transform.position=Feet;
            actor=obj.AddComponent<SpriteRenderer>();
            actor.flipX=true;
            actor.sprite=frames[0];
            clock=0;
            paused=false;
            if(laugh==null) return;
            voice=obj.AddComponent<AudioSource>();
            voice.playOnAwake=false;
            voice.loop=true;
            voice.spatialBlend=0;
            voice.volume=0;
            voice.clip=laugh;
        }

        void LateUpdate()
        {
            if(actor==null) return;
            var hero=HeroController.instance;
            if(hero==null||Time.timeScale<=0||hero.IsPaused())
            {
                if(!paused&&voice!=null) voice.Pause();
                paused=true;
                return;
            }
            clock=(clock+Time.deltaTime)%(Frames/(float)Fps);
            float phase=clock;
            if(voice!=null)
            {
                if(paused) voice.UnPause();
                float distance=Vector2.Distance(hero.transform.position,Feet);
                float level=volume.Value*Mathf.SmoothStep(1,0,Mathf.InverseLerp(4,18,distance));
                if(level>0)
                {
                    if(!voice.isPlaying)
                    {
                        var sfx=hero.GetComponent<AudioSource>();
                        if(sfx!=null) voice.outputAudioMixerGroup=sfx.outputAudioMixerGroup;
                        voice.Play();
                    }
                    voice.volume=level;
                    if(voice.isPlaying) phase=voice.time;
                }
                else if(voice.isPlaying) voice.Stop();
            }
            paused=false;
            actor.sprite=frames[(int)(phase*Fps)%Frames];
        }

        void Remove()
        {
            if(voice!=null) voice.Stop();
            if(actor!=null) Destroy(actor.gameObject);
            voice=null;
            actor=null;
        }

        void OnDestroy()
        {
            SceneManager.activeSceneChanged-=Changed;
            Remove();
            foreach(var sprite in frames) if(sprite!=null) Destroy(sprite);
            if(laugh!=null) Destroy(laugh);
            if(atlas!=null) Destroy(atlas);
        }
    }
}
