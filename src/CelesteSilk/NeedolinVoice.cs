using System;
using System.IO;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace CelesteSilk
{
    internal static class NeedolinVoice
    {
        private const string NormalClip = "hornet_needolin_general_02";
        private const string BeastlingClip = "needolin_bell_beast_v2";
        private const string ElegyClip = "needolin_alt_melodies_deep";
        private static readonly VoiceLoop Normal = new("Needolin.wav");
        private static readonly VoiceLoop Beastling = new("Needolin-BeastlingCall.wav");
        private static readonly VoiceLoop Elegy = new("Needolin-ElegyOfTheDeep.wav");

#if DEVELOPER_TESTS
        internal static string? TestFile, TestDirectory;
#endif

        internal static void SelectClip(ref AudioClip __1)
        {
            if (__1 == null || __1.name != NormalClip || OverrideNeedolinLoop.IsOverridden ||
                HeroController.instance?.cState?.needolinPlayingMemory == true)
                return;

            var replacement = Select(Normal);
            if (replacement != null)
                __1 = replacement;
        }

        // The directional melodies are assigned by the hero's FSM before its
        // native synchronization and fade actions run.
        internal static void SelectDirectionalClip(SetAudioClip __instance, out FsmObject? __state)
        {
            __state = null;
            var hero = HeroController.instance;
            if (hero == null || __instance.Owner != hero.gameObject || OverrideNeedolinLoop.IsOverridden ||
                hero.cState?.needolinPlayingMemory == true ||
                __instance.audioClip?.Value is not AudioClip original)
                return;

            var loop = DirectionalLoop(original.name);
            if (loop == null)
                return;

            var replacement = Select(loop);
            if (replacement != null)
            {
                __state = __instance.audioClip;
                __instance.audioClip = new FsmObject { Value = replacement };
            }
        }

        internal static void RestoreDirectionalClip(SetAudioClip __instance, FsmObject? __state)
        {
            if (__state != null)
                __instance.audioClip = __state;
        }

        internal static bool SyncDirectionalAudio(AudioPlaySynced __instance)
        {
            var hero = HeroController.instance;
            if (hero == null || __instance.Owner != hero.gameObject ||
                __instance.ReadSource?.Name != "Needolin Audio")
                return true;

            var target = __instance.Fsm.GetOwnerDefaultTarget(__instance.Target)?.GetComponent<AudioSource>();
            var source = __instance.ReadSource.Value?.GetComponent<AudioSource>();
            if (target == null || source == null || !source.isPlaying ||
                target.clip == null || source.clip == null)
                return true;

            var clip = target.clip;
            bool usesVoice = clip == Beastling.Clip || clip == Elegy.Clip ||
                (source.clip == Normal.Clip && DirectionalLoop(clip.name) != null);
            int samples = source.timeSamples;
            if (!usesVoice || (source.clip.frequency == clip.frequency && samples < clip.samples))
                return true;

            // The game copies sample positions directly. Convert to the
            // target clip's rate and wrap when its loop is shorter.
            if (!target.isPlaying)
                target.Play();
            target.timeSamples = (int)((long)samples * clip.frequency / source.clip.frequency % clip.samples);
            return false;
        }

        private static VoiceLoop? DirectionalLoop(string clipName) => clipName switch
        {
            BeastlingClip => Beastling,
            ElegyClip => Elegy,
            _ => null
        };

        private static AudioClip? Select(VoiceLoop loop)
        {
            var plugin = Plugin.Instance;
            if (plugin == null || !plugin.VoiceEnabled.Value || !Runtime.Enabled)
                return null;

            string path = Path.Combine(Path.GetDirectoryName(plugin.Info.Location)!, loop.FileName);
#if DEVELOPER_TESTS
            if (TestDirectory != null) path = Path.Combine(TestDirectory, loop.FileName);
            if (loop == Normal && TestFile != null)
                path = TestFile;
#endif
            return loop.GetClip(path, plugin);
        }

        internal static void Dispose()
        {
            Normal.Dispose();
            Beastling.Dispose();
            Elegy.Dispose();
        }

        private sealed class VoiceLoop
        {
            private const int MaxBytes = 8 * 1024 * 1024;
            private float level = -1;
            private DateTime stamp;
            private long size;
            private string? error;

            internal VoiceLoop(string fileName) { FileName = fileName; }
            internal string FileName { get; }
            internal AudioClip? Clip { get; private set; }

            internal AudioClip? GetClip(string path, Plugin plugin)
            {
                try
                {
                    var file = new FileInfo(path);
                    if (!file.Exists)
                    {
                        level = -1;
                        error = null;
                        return null;
                    }
                    long length = file.Length;
                    DateTime modified = file.LastWriteTimeUtc;
                    float gain = plugin.VoiceVolume.Value;
                    if (Clip == null || stamp != modified || size != length || level != gain)
                    {
                        using var stream = file.OpenRead();
                        Load(stream, gain, "Madeline " + Path.GetFileNameWithoutExtension(FileName));
                        stamp = modified;
                        size = length;
                        level = gain;
                        error = null;
                    }
                    return Clip;
                }
                catch (Exception ex)
                {
                    if (error != ex.Message)
                        plugin.Report("Using native Needolin for " + FileName + ". " + ex.Message);
                    error = ex.Message;
                    level = -1;
                    return null;
                }
            }

            private void Load(Stream stream, float gain, string clipName)
            {
                using var reader = new BinaryReader(stream);
                if (stream.Length < 44 || stream.Length > MaxBytes || reader.ReadUInt32() != 0x46464952 ||
                    reader.ReadUInt32() != stream.Length - 8 || reader.ReadUInt32() != 0x45564157)
                    throw new InvalidDataException("Expected a RIFF WAVE voice file up to 8 MiB.");

                int channels = 0, rate = 0, bytes = 0;
                long offset = 0;
                // WAV exports can have LIST, JUNK or cue chunks before the PCM.
                while (stream.Position + 8 <= stream.Length)
                {
                    uint id = reader.ReadUInt32(), length = reader.ReadUInt32();
                    long next = stream.Position + length + (length & 1);
                    if (next > stream.Length)
                        throw new InvalidDataException("Truncated WAV chunk.");
                    if (id == 0x20746d66) // fmt
                    {
                        if (length < 16 || reader.ReadUInt16() != 1)
                            throw new InvalidDataException("Expected PCM WAV.");
                        channels = reader.ReadUInt16();
                        rate = reader.ReadInt32();
                        if (channels < 1 || channels > 2 || rate < 8000 || rate > 96000 ||
                            reader.ReadInt32() != rate * channels * 2 ||
                            reader.ReadUInt16() != channels * 2 || reader.ReadUInt16() != 16)
                            throw new InvalidDataException("Expected 16-bit mono or stereo at 8-96 kHz.");
                    }
                    else if (id == 0x61746164) // data
                    {
                        bytes = (int)length;
                        offset = stream.Position;
                    }
                    stream.Position = next;
                }

                if (channels == 0 || bytes == 0 || bytes % (2 * channels) != 0)
                    throw new InvalidDataException("Missing or incomplete WAV frames.");
                stream.Position = offset;
                var samples = new float[bytes / 2];
                for (int i = 0; i < samples.Length; i++)
                    samples[i] = reader.ReadInt16() * (gain / 32768f);

                int frames = samples.Length / channels;
                var nextClip = Clip;
                if (nextClip == null || nextClip.name != clipName || nextClip.channels != channels ||
                    nextClip.samples != frames || nextClip.frequency != rate)
                    nextClip = AudioClip.Create(clipName, frames, channels, rate, false);
                try
                {
                    if (nextClip == null || !nextClip.SetData(samples, 0))
                        throw new InvalidOperationException("Unity refused voice data.");
                }
                catch
                {
                    if (nextClip != Clip && nextClip != null)
                        UnityEngine.Object.Destroy(nextClip);
                    throw;
                }
                if (Clip != null && Clip != nextClip)
                    UnityEngine.Object.Destroy(Clip);
                Clip = nextClip;
            }

            internal void Dispose()
            {
                if (Clip != null)
                    UnityEngine.Object.Destroy(Clip);
                Clip = null;
            }
        }
    }
}
