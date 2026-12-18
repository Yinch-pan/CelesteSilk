using System;
using System.IO;
using UnityEngine;

namespace CelesteSilk
{
    internal static class PcmWave
    {
        private const int MaxBytes = 8 * 1024 * 1024;
        internal static AudioClip Read(Stream stream, string clipName, float gain=1, AudioClip? previous=null)
        {
            using var reader = new BinaryReader(stream);
            if (stream.Length < 44 || stream.Length > MaxBytes || reader.ReadUInt32() != 0x46464952 ||
                reader.ReadUInt32() != stream.Length - 8 || reader.ReadUInt32() != 0x45564157)
                throw new InvalidDataException("Expected a RIFF WAVE file up to 8 MiB.");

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
            var nextClip = previous;
            if (nextClip == null || nextClip.name != clipName || nextClip.channels != channels ||
                nextClip.samples != frames || nextClip.frequency != rate)
                nextClip = AudioClip.Create(clipName, frames, channels, rate, false);
            try
            {
                if (nextClip == null || !nextClip.SetData(samples, 0))
                    throw new InvalidOperationException("Unity refused audio data.");
            }
            catch
            {
                if (nextClip != previous && nextClip != null)
                    UnityEngine.Object.Destroy(nextClip);
                throw;
            }
            if (previous != null && previous != nextClip)
                UnityEngine.Object.Destroy(previous);
            return nextClip;
        }
    }
}
