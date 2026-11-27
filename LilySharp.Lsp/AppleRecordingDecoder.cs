// Lily# - Music notation compiler
// Copyright (C) 2025-2026 Yoshifumi Tsuda
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using NAudio.Wave;

namespace LilySharp.Lsp;

/// <summary>
/// <see cref="RecordingDecoder"/> on macOS: an m4a / mp4 / aac decoded by the system's AudioToolbox
/// (ExtAudioFile; part of macOS, nothing to carry) into the float WAV the preview's webview reads.
/// Orecchiante's request 31 (2026-11-27): Orecchiante converts an m4a on macOS — the iPhone's Voice
/// Memos and Apple Music write m4a — and the preview could not play the recording beside the chart.
/// </summary>
/// <remarks>
/// <para>
/// The reading is Orecchiante's own (src/Orecchiante/Apple.cs, the same author, Apache-2.0), kept to
/// the recording's channels instead of averaged. ExtAudioFile goes by the encoder's silence as the file
/// says it (MP4's edit list or iTunSMPB), as a player does, so nothing is cut here — the seconds are
/// already a player's, as Orecchiante's bar seconds are (Orecchiante measures where a click comes
/// against ffmpeg on its CI's macOS, tests/Orecchiante.Tests/AudioTests.cs).
/// </para>
/// <para>
/// ⚠️ NOT RUN ON A MAC BY LILY#: written on Windows (2026-11-27, no Mac at hand); Orecchiante's copy
/// runs on its CI's macOS. AudioToolbox has no WMA decoder: a .wma is refused on macOS
/// (<see cref="RecordingDecoder.MacInputs"/>).
/// </para>
/// </remarks>
[SupportedOSPlatform("macos")]
internal static class AppleRecordingDecoder
{
    private const string Toolbox = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private const string Foundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public static (int Rate, int Channels, double Seconds) DecodeToWav(string input, string output)
    {
        IntPtr url = Url(input), file = IntPtr.Zero;
        try
        {
            Check(ExtAudioFileOpenURL(url, out file), "open");
            var format = new Asbd();
            uint size = (uint)Marshal.SizeOf<Asbd>();
            Check(ExtAudioFileGetProperty(file, Code("ffmt"), ref size, ref format), "the file's format");
            int channels = (int)format.ChannelsPerFrame, rate = (int)Math.Round(format.SampleRate);
            if (channels < 1 || rate < 1)
                throw new InvalidDataException("no sound in it");
            var client = new Asbd
            {
                SampleRate = format.SampleRate, FormatId = Code("lpcm"), FormatFlags = 1 | 8,       // float, packed
                BytesPerPacket = (uint)(4 * channels), FramesPerPacket = 1, BytesPerFrame = (uint)(4 * channels),
                ChannelsPerFrame = (uint)channels, BitsPerChannel = 32,
            };
            Check(ExtAudioFileSetProperty(file, Code("cfmt"), (uint)Marshal.SizeOf<Asbd>(), ref client), "the samples' format");
            const int Frames = 16384;
            var buffer = new float[Frames * channels];
            long written = 0;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                using var writer = new WaveFileWriter(output, WaveFormat.CreateIeeeFloatWaveFormat(rate, channels));
                while (true)
                {
                    var list = new BufferList { Count = 1, Buffer = new AudioBuffer { Channels = (uint)channels, Bytes = (uint)(buffer.Length * 4), Data = handle.AddrOfPinnedObject() } };
                    uint frames = Frames;
                    Check(ExtAudioFileRead(file, ref frames, ref list), "the samples");
                    if (frames == 0)
                        break;
                    writer.WriteSamples(buffer, 0, (int)frames * channels);
                    written += frames;
                }
            }
            finally { handle.Free(); }
            if (written == 0)
                throw new InvalidDataException("no sound in it");
            return (rate, channels, written / (double)rate);
        }
        finally
        {
            if (file != IntPtr.Zero)
                ExtAudioFileDispose(file);
            CFRelease(url);
        }
    }

    private static IntPtr Url(string path)
    {
        var bytes = Encoding.UTF8.GetBytes(Path.GetFullPath(path));
        IntPtr url = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, bytes, bytes.Length, false);
        return url != IntPtr.Zero ? url : throw new InvalidDataException("not a path macOS takes");
    }

    /// <summary>An OSStatus in words: often four letters ('typ?', 'fmt?').</summary>
    private static void Check(int status, string what)
    {
        if (status == 0)
            return;
        var b = BitConverter.GetBytes(status);
        string code = b.All(c => c is >= 0x20 and < 0x7F) ? $"'{(char)b[3]}{(char)b[2]}{(char)b[1]}{(char)b[0]}'" : status.ToString(System.Globalization.CultureInfo.InvariantCulture);
        throw new InvalidDataException($"not a recording this reads (macOS did not read {what}: {code})");
    }

    private static uint Code(string four) => (uint)(four[0] << 24 | four[1] << 16 | four[2] << 8 | four[3]);

    [StructLayout(LayoutKind.Sequential)]
    private struct Asbd
    {
        public double SampleRate;
        public uint FormatId, FormatFlags, BytesPerPacket, FramesPerPacket, BytesPerFrame, ChannelsPerFrame, BitsPerChannel, Reserved;
    }

    // AudioBufferList with its one AudioBuffer: the count, then at 8 (the buffer aligned as its
    // pointer is) the channels, the bytes and the data.
    [StructLayout(LayoutKind.Sequential)]
    private struct BufferList
    {
        public uint Count;
        public AudioBuffer Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioBuffer
    {
        public uint Channels;
        public uint Bytes;
        public IntPtr Data;
    }

    [DllImport(Toolbox)] private static extern int ExtAudioFileOpenURL(IntPtr url, out IntPtr file);
    [DllImport(Toolbox)] private static extern int ExtAudioFileGetProperty(IntPtr file, uint id, ref uint size, ref Asbd data);
    [DllImport(Toolbox)] private static extern int ExtAudioFileSetProperty(IntPtr file, uint id, uint size, ref Asbd data);
    [DllImport(Toolbox)] private static extern int ExtAudioFileRead(IntPtr file, ref uint frames, ref BufferList data);
    [DllImport(Toolbox)] private static extern int ExtAudioFileDispose(IntPtr file);
    [DllImport(Foundation)] private static extern IntPtr CFURLCreateFromFileSystemRepresentation(IntPtr allocator, byte[] path, nint length, [MarshalAs(UnmanagedType.U1)] bool directory);
    [DllImport(Foundation)] private static extern void CFRelease(IntPtr cf);
}
