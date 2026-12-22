using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace CelesteSilk
{
    [Flags]
    internal enum MoveKey
    {
        Left=1, Right=2, Up=4, Down=8, Jump=16, Dash=32, Grab=64, CrouchDash=128, Cloak=256,
        Refill=512, Directions=Left|Right|Up|Down
    }

    // ConfigurationManager discovers these fields by name. It remains optional.
    internal sealed class ConfigurationManagerAttributes
    {
        public delegate void KeyDrawer(ConfigEntryBase setting,ref bool listening);
        public KeyDrawer? CustomHotkeyDrawer;
        public string? DispName;
        public int? Order;
        public bool? Browsable;
    }

    internal struct BoundInput
    {
        internal MoveKey Held, Pressed;
        internal bool LinkedDash;
        internal bool Down(MoveKey action) => (Pressed&action)!=0;
        internal bool Active(MoveKey action) => (Held&action)!=0;
        internal float Axis(MoveKey action,float native) => Active(action)?1f:native;
    }

    internal sealed class CrestBindings
    {
        readonly Dictionary<MoveKey,ConfigEntry<string>> entries=new();
        readonly Dictionary<KeyCode,MoveKey> actions=new();
        static readonly KeyCode[] codes=(KeyCode[])Enum.GetValues(typeof(KeyCode));
        static readonly Func<KeyCode,bool> held=Input.GetKey, pressed=Input.GetKeyDown;
        int captureFrame=-10;
        internal bool Capturing => Time.frameCount-captureFrame<=1;
        internal ConfigEntry<string> this[MoveKey action] => entries[action];

        internal CrestBindings(ConfigFile config)
        {
            void Bind(MoveKey action,string key,string label,string initial="None",string? legacy=null)
            {
                var tag=new ConfigurationManagerAttributes {
                    DispName=label,Order=100-entries.Count,CustomHotkeyDrawer=Draw
                };
                var entry=config.Bind("Input",key,initial,new ConfigDescription(
                    "蔚蓝专用。点 + 添加，点已有按键移除。可与其他动作共用。原版按键保留。\n"+
                    "Madeline only. Add with + or click a key to remove it. Keys can be shared. Native bindings stay active.",null,tag));
                entries.Add(action,entry);
                if(legacy!=null)
                {
                    // Consume the old secondary key once, including custom bindings.
                    var alt=config.Bind("Input",legacy,KeyCode.None,new ConfigDescription(
                        "Migrated into "+key,null,new ConfigurationManagerAttributes{Browsable=false}));
                    if(alt.Value!=KeyCode.None)
                    {
                        Add(entry,alt.Value);
                        alt.Value=KeyCode.None;
                    }
                }
                entry.SettingChanged+=(_,__)=>Rebuild();
            }
            Bind(MoveKey.Up,"UpAlt","向上 / Up");
            Bind(MoveKey.Down,"DownAlt","向下 / Down");
            Bind(MoveKey.Left,"LeftAlt","向左 / Left");
            Bind(MoveKey.Right,"RightAlt","向右 / Right");
            Bind(MoveKey.Jump,"JumpAlt","跳跃 / Jump");
            Bind(MoveKey.Dash,"DashAlt","冲刺 / Dash");
            Bind(MoveKey.Grab,"GrabKey","抓握 / Grab","LeftShift","GrabAlt");
            Bind(MoveKey.CrouchDash,"CrouchDashKey","蹲冲 / Crouch Dash","B","CrouchDashAlt");
            Bind(MoveKey.Cloak,"SummonKey","穿脱披风 / Cloak","H","SummonAlt");
            Bind(MoveKey.Refill,"RefillKey","耗丝补冲 / Refill");
            Rebuild();
        }

        static List<KeyCode> Parse(string value)
        {
            var keys=new List<KeyCode>();
            foreach(string part in value.Split(',', '，'))
                if(Enum.TryParse(part.Trim(),true,out KeyCode key)&&key!=KeyCode.None&&
                   Enum.IsDefined(typeof(KeyCode),key)&&!keys.Contains(key)) keys.Add(key);
            return keys;
        }

        static void Add(ConfigEntry<string> entry,KeyCode key)
        {
            var keys=Parse(entry.Value);
            if(keys.Contains(key)) return;
            keys.Add(key);
            entry.Value=string.Join(", ",keys);
        }

        void Rebuild()
        {
            actions.Clear();
            foreach(var entry in entries)
                foreach(var key in Parse(entry.Value.Value))
                {
                    actions.TryGetValue(key,out var existing);
                    actions[key]=existing|entry.Key;
                }
        }

        internal BoundInput Read() => Sample(held,pressed);

        internal BoundInput Sample(Func<KeyCode,bool> isHeld,Func<KeyCode,bool> isPressed)
        {
            BoundInput result=default;
            if(!Runtime.Enabled||Capturing) return result;
            foreach(var pair in actions)
            {
                if(isHeld(pair.Key)) result.Held|=pair.Value;
                if(!isPressed(pair.Key)) continue;
                result.Pressed|=pair.Value;
                result.Held|=pair.Value&MoveKey.Directions;
                result.LinkedDash|=(pair.Value&MoveKey.Directions)!=0&&
                    (pair.Value&(MoveKey.Dash|MoveKey.CrouchDash))!=0;
            }
            return result;
        }

        void Draw(ConfigEntryBase setting,ref bool listening)
        {
            var entry=(ConfigEntry<string>)setting;
            if(listening)
            {
                captureFrame=Time.frameCount;
                // Decide the layout once per frame so Repaint sees the same buttons.
                if(Event.current.type==EventType.Layout)
                {
                    foreach(var key in codes)
                    {
                        if(key==KeyCode.None||!Input.GetKeyDown(key)) continue;
                        if(key!=KeyCode.Escape) Add(entry,key);
                        listening=false;
                        break;
                    }
                }
                if(listening)
                {
                    GUILayout.Label("按下新键 / Press a key    Esc 取消");
                    return;
                }
            }

            var keys=Parse(entry.Value);
            GUILayout.BeginVertical();
            for(int i=0;i<=keys.Count;i+=2)
            {
                GUILayout.BeginHorizontal();
                for(int j=i;j<=keys.Count&&j<i+2;j++)
                {
                    if(j==keys.Count)
                    {
                        if(GUILayout.Button("+ 添加 / Add"))
                        {
                            GUI.FocusControl(null);
                            captureFrame=Time.frameCount;
                            listening=true;
                        }
                    }
                    else if(GUILayout.Button("− "+keys[j]))
                    {
                        keys.RemoveAt(j);
                        entry.Value=keys.Count==0?"None":string.Join(", ",keys);
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }
    }
}
