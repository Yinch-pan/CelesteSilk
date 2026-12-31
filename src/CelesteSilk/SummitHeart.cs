using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CelesteSilk
{
    internal sealed class SummitHeart
    {
        internal const string Room="Peak_08b";
        // Use the same world pixel for the sprite, its effects and the contact box.
        internal const float HeartPixel=1.6f*Runtime.ReferencePixel;
        // Left of the tuning fork, outside the inspection prompt and Fayforn's perch.
        internal static readonly Vector2 Anchor=new Vector2(275.4f,106.6f);
        readonly ConfigEntry<int> spent;
        readonly ConfigEntry<float> volume;
        readonly ConfigEntry<bool> enabled;
        HeartArt? art;
        int slot;
        Scene lastScene;
        bool inSummit;
        float age,burst=-1,bump,fade=-1;
        Vector2 push;
        internal bool HoldInput=>burst>=2.2f;
        internal bool Waiting=>burst>=3.2f&&fade<0;
        internal void Continue() { if(Waiting) { fade=0; art?.ReleaseSound(); } }
        bool touching;
        TimeManager.TimeControlInstance? slow;
        Vector2 center;
        internal SummitHeart(ConfigFile config)
        {
            enabled=config.Bind("Summit","BlueHeart",true,"Enable the crystal heart at the summit of Mount Fay.");
            volume=config.Bind("Audio","HeartVolume",.7f,new ConfigDescription("Summit heart effects.",new AcceptableValueRange<float>(0,1)));
            spent=config.Bind("Summit","SpentSlots",0,new ConfigDescription("Collected until resting. One bit per profile.",null,
                new ConfigurationManagerAttributes{Browsable=false}));
        }
        internal void Update(Runtime? r)
        {
            var pd=PlayerData.HasInstance?PlayerData.instance:null;
            int bit=pd!=null&&pd.profileID>=0&&pd.profileID<31?1<<pd.profileID:0;
            // Check even outside the summit and when a different crest is equipped.
            if((spent.Value&bit)!=0&&pd!.atBench) spent.Value&=~bit;
            if(slot!=bit) { Dispose(); slot=bit; }
            var current=SceneManager.GetActiveScene();
            if(current!=lastScene)
            {
                lastScene=current;
                inSummit=current.name==Room;
                if(art!=null) Dispose();
            }
            if(!inSummit||!enabled.Value||bit==0||r==null||!r.ShowResources||!HeartArt.Available||
               (burst<0&&(spent.Value&slot)!=0))
            { if(art!=null) Dispose(); return; }
            if(r.Hero.IsPaused()) return;
            if(art!=null&&!art.Active) { Dispose(); return; }
            if(art==null)
            {
                art=new HeartArt();
                try { art.Create(r); }
                catch(Exception e)
                {
                    Dispose();
                    Plugin.Instance!.Report("Summit heart disabled: "+e.Message);
                    enabled.Value=false;
                    return;
                }
            }
            if(burst>=0)
            {
                float dt=Mathf.Min(Time.unscaledDeltaTime,.1f);
                float prevBurst=burst;
                burst+=dt;
                if(burst>=.2f)
                {
                    if(prevBurst<.2f) CameraShake.Shake(CameraShakeCues.SmallShake);
                    slow??=TimeManager.CreateTimeControl(1f);
                    slow.TimeScale=Mathf.Max(0,.5f-(burst-.2f)*.25f);
                }
                if(Waiting)
                {
                    var actions=Bridge.Input(r.Hero).inputActions;
                    if(actions.Jump.WasPressed||actions.Attack.WasPressed||actions.Dash.WasPressed||
                       Plugin.Instance!.Bindings.Read().Down(MoveKey.Jump)||Input.GetKeyDown(KeyCode.Return)||
                       Input.GetKeyDown(KeyCode.Space)||Input.GetKeyDown(KeyCode.Escape)||
                       Input.GetKeyDown(KeyCode.JoystickButton0)||Input.GetKeyDown(KeyCode.JoystickButton1))
                        Continue();
                }
                if(fade>=0)
                {
                    fade+=dt;
                    if(fade>=.5f) { Dispose(); return; }
                }
                art.Burst(burst,(Vector2)r.Hero.transform.position-Anchor,HeartPixel);
                return;
            }
            float prev=age;
            age+=Time.deltaTime;
            bump=Mathf.Max(0,bump-Time.deltaTime);
            center=Anchor;
            float distance=Vector2.Distance(r.Body.position,center);
            float gain=volume.Value*Mathf.Clamp01((16-distance)/11);
            if((int)(prev/2.3f)!=(int)(age/2.3f)) art.Beat(gain);
            art.Idle(center,age,bump,push,HeartPixel);
        }

        // Convert the fixed 16 x 16 box to motor units, independent of the sprite bob.
        internal bool Touch(Runtime r,float startX,float startY)
        {
            if(art==null||burst>=0||!art.Active||r.Motor.WaitingForAim||r.Motor.Frozen||r.Motor.PickingUp) return false;
            var m=r.Motor;
            Vector2 from=new Vector2(startX,startY+m.Height*.5f)-center/r.Scale;
            Vector2 to=new Vector2(m.X,m.Y+m.Height*.5f)-center/r.Scale;
            float entry=0,exit=1;
            bool Across(float p,float q,float radius)
            {
                if(p==q) return Mathf.Abs(p)<radius;
                float a=(-radius-p)/(q-p),b=(radius-p)/(q-p);
                entry=Mathf.Max(entry,Mathf.Min(a,b));
                exit=Mathf.Min(exit,Mathf.Max(a,b));
                return entry<exit;
            }
            float halfHeart=8*HeartPixel/r.Scale;
            if(!Across(from.x,to.x,halfHeart+m.HalfWidth)||!Across(from.y,to.y,halfHeart+m.Height*.5f))
            { touching=false; return false; }
            bool collect=m.DashAttacking;
            if(!collect&&touching) return false;
            touching=true;
            m.HeartContact(to.x,to.y,collect);
            if(!collect)
            {
                if(bump<=.7f) art.Bump(volume.Value);
                bump=.8f;
                push=to.normalized;
                return false;
            }
            burst=0;
            spent.Value|=slot;
            art.Collect(volume.Value);
            return true;
        }
        internal void Overlay()
        {
            if(art!=null&&burst>=0&&Event.current.type==EventType.Repaint)
                art.Overlay(burst,fade);
        }
        void EndSlow() { slow?.Release(); slow=null; }
        internal void Dispose()
        {
            EndSlow();
            art?.Dispose(); art=null;
            touching=false; age=bump=0; burst=fade=-1;
        }
    }
}
