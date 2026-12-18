using System;
using System.IO;
using UnityEngine;

namespace CelesteSilk
{
    internal sealed class RefillSound
    {
        AudioClip? clip;
#if DEVELOPER_TESTS
        internal AudioClip? Clip => clip;
        internal int Plays { get; private set; }
#endif
        // Decode once at startup so a refill never blocks movement on file I/O.
        internal void Load(string path)
        {
            Dispose();
            if(File.Exists(path))
            {
                try
                {
                    using var file=File.OpenRead(path);
                    clip=PcmWave.Read(file,"Madeline DashRefill");
                    return;
                }
                catch(Exception ex) { Plugin.Instance?.Report("Using built-in refill sound. "+ex.Message); }
            }
            try
            {
                using var data=typeof(RefillSound).Assembly.GetManifestResourceStream("CelesteSilk.CrystalPulse.wav");
                clip=PcmWave.Read(data!,"Madeline CrystalPulse");
            }
            catch(Exception ex) { Plugin.Instance?.Report("Refill sound unavailable. "+ex.Message); }
        }

        internal void Play(HeroController hero,float volume)
        {
            if(volume<=0||clip==null) return;
            // Share the hero's SFX mixer without replacing the current clip.
            var source=hero.GetComponent<AudioSource>();
            if(source==null||!source.isActiveAndEnabled) return;
            source.PlayOneShot(clip,volume);
#if DEVELOPER_TESTS
            Plays++;
#endif
        }

        internal void Dispose()
        {
            if(clip!=null) UnityEngine.Object.Destroy(clip);
            clip=null;
        }
    }
}
