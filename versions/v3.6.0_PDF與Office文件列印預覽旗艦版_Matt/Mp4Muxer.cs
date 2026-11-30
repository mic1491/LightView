using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LightView
{
    // Windows Native Media Foundation H.264 Video + AAC Audio MP4 SinkWriter Muxer
    // Uses built-in Windows 10/11 mfplat.dll & mfreadwrite.dll (Zero external DLLs or installs required!)
    // Produces 100% standard ISO Base Media H.264/AAC .MP4 playable on Windows, macOS, iPhone, Android, LINE, YouTube, and browsers.
    public static class NativeMp4Muxer
    {
        private const uint MF_VERSION = 0x00020070; // Media Foundation Win7+ SDK version
        private const uint MFSTARTUP_NOSOCKET = 0x1;

        private static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00AA00389B71");
        private static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00AA00389B71");

        private static readonly Guid MFVideoFormat_H264 = new Guid("34363248-0000-0010-8000-00AA00389B71");
        private static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00AA00389B71");

        private static readonly Guid MFAudioFormat_AAC = new Guid("00001610-0000-0010-8000-00AA00389B71");
        private static readonly Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00AA00389B71");

        private static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        private static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        private static readonly Guid MF_MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        private static readonly Guid MF_MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        private static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        private static readonly Guid MF_MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        private static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");

        private static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        private static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        private static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        private static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        private static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");

        private static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFStartup(uint version, uint dwFlags);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFShutdown();

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateMediaType(out IMFMediaType ppMFType);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateMemoryBuffer(uint cbMaxLength, out IMFMediaBuffer ppBuffer);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateSample(out IMFSample ppIMFSample);

        [DllImport("mfplat.dll", ExactSpelling = true)]
        private static extern int MFCreateAttributes(out IMFAttributes ppMFAttributes, uint cInitialSize);

        [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int MFCreateSinkWriterFromURL(
            [MarshalAs(UnmanagedType.LPWStr)] string pwszOutputURL,
            IntPtr pByteStream,
            IMFAttributes pAttributes,
            out IMFSinkWriter ppSinkWriter);

        // We only call methods on IMFAttributes/IMFMediaType up to SetUINT64/SetGUID/SetUINT32
        // Careful with COM vtable layout! Let's invoke IMFMediaType / IMFSinkWriter / IMFSample / IMFMediaBuffer via exact COM vtable interfaces.
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3")]
        private interface IMFAttributes
        {
            int GetItem([In] ref Guid guidKey, IntPtr pValue);
            int GetItemType([In] ref Guid guidKey, out int pType);
            int CompareItem([In] ref Guid guidKey, IntPtr Value, out int pbResult);
            int Compare(IMFAttributes pTheirs, int MatchType, out int pbResult);
            int GetUINT32([In] ref Guid guidKey, out uint punValue);
            int GetUINT64([In] ref Guid guidKey, out ulong punValue);
            int GetDouble([In] ref Guid guidKey, out double pfValue);
            int GetGUID([In] ref Guid guidKey, out Guid pguidValue);
            int GetStringLength([In] ref Guid guidKey, out uint pcchLength);
            int GetString([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, IntPtr pcchLength);
            int GetAllocatedString([In] ref Guid guidKey, IntPtr ppwszValue, out uint pcchLength);
            int GetBlobSize([In] ref Guid guidKey, out uint pcbBlobSize);
            int GetBlob([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pBuf, uint cbBufSize, IntPtr pcbBlobSize);
            int GetAllocatedBlob([In] ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            int GetUnknown([In] ref Guid guidKey, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            int SetItem([In] ref Guid guidKey, IntPtr Value);
            int DeleteItem([In] ref Guid guidKey);
            int DeleteAllItems();
            int SetUINT32([In] ref Guid guidKey, uint unValue);
            int SetUINT64([In] ref Guid guidKey, ulong unValue);
            int SetDouble([In] ref Guid guidKey, double fValue);
            int SetGUID([In] ref Guid guidKey, [In] ref Guid guidValue);
            int SetString([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            int SetBlob([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] pBuf, uint cbBufSize);
            int SetUnknown([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
            int LockStore();
            int UnlockStore();
            int GetCount(out uint pcItems);
            int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            int CopyAllItems(IMFAttributes pDest);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555")]
        private interface IMFMediaType
        {
            // IMFAttributes base methods (30 methods)
            int GetItem([In] ref Guid guidKey, IntPtr pValue);
            int GetItemType([In] ref Guid guidKey, out int pType);
            int CompareItem([In] ref Guid guidKey, IntPtr Value, out int pbResult);
            int Compare(IMFAttributes pTheirs, int MatchType, out int pbResult);
            int GetUINT32([In] ref Guid guidKey, out uint punValue);
            int GetUINT64([In] ref Guid guidKey, out ulong punValue);
            int GetDouble([In] ref Guid guidKey, out double pfValue);
            int GetGUID([In] ref Guid guidKey, out Guid pguidValue);
            int GetStringLength([In] ref Guid guidKey, out uint pcchLength);
            int GetString([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, IntPtr pcchLength);
            int GetAllocatedString([In] ref Guid guidKey, IntPtr ppwszValue, out uint pcchLength);
            int GetBlobSize([In] ref Guid guidKey, out uint pcbBlobSize);
            int GetBlob([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pBuf, uint cbBufSize, IntPtr pcbBlobSize);
            int GetAllocatedBlob([In] ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            int GetUnknown([In] ref Guid guidKey, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            int SetItem([In] ref Guid guidKey, IntPtr Value);
            int DeleteItem([In] ref Guid guidKey);
            int DeleteAllItems();
            int SetUINT32([In] ref Guid guidKey, uint unValue);
            int SetUINT64([In] ref Guid guidKey, ulong unValue);
            int SetDouble([In] ref Guid guidKey, double fValue);
            int SetGUID([In] ref Guid guidKey, [In] ref Guid guidValue);
            int SetString([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            int SetBlob([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] pBuf, uint cbBufSize);
            int SetUnknown([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
            int LockStore();
            int UnlockStore();
            int GetCount(out uint pcItems);
            int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            int CopyAllItems(IMFAttributes pDest);

            // IMFMediaType methods
            int GetMajorType(out Guid pguidMajorType);
            int IsCompressedFormat(out int pfCompressed);
            int IsEqual(IMFMediaType pIMediaType, out uint pdwFlags);
            int GetRepresentation(Guid guidRepresentation, out IntPtr ppvRepresentation);
            int FreeRepresentation(Guid guidRepresentation, IntPtr pvRepresentation);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("045FA593-8799-42b8-BC8D-8968C6453507")]
        private interface IMFMediaBuffer
        {
            int Lock(out IntPtr ppbBuffer, out uint pcbMaxLength, out uint pcbCurrentLength);
            int Unlock();
            int GetCurrentLength(out uint pcbCurrentLength);
            int SetCurrentLength(uint cbCurrentLength);
            int GetMaxLength(out uint pcbMaxLength);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4")]
        private interface IMFSample
        {
            // IMFAttributes base methods (30 methods)
            int GetItem([In] ref Guid guidKey, IntPtr pValue);
            int GetItemType([In] ref Guid guidKey, out int pType);
            int CompareItem([In] ref Guid guidKey, IntPtr Value, out int pbResult);
            int Compare(IMFAttributes pTheirs, int MatchType, out int pbResult);
            int GetUINT32([In] ref Guid guidKey, out uint punValue);
            int GetUINT64([In] ref Guid guidKey, out ulong punValue);
            int GetDouble([In] ref Guid guidKey, out double pfValue);
            int GetGUID([In] ref Guid guidKey, out Guid pguidValue);
            int GetStringLength([In] ref Guid guidKey, out uint pcchLength);
            int GetString([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszValue, uint cchBufSize, IntPtr pcchLength);
            int GetAllocatedString([In] ref Guid guidKey, IntPtr ppwszValue, out uint pcchLength);
            int GetBlobSize([In] ref Guid guidKey, out uint pcbBlobSize);
            int GetBlob([In] ref Guid guidKey, [Out, MarshalAs(UnmanagedType.LPArray)] byte[] pBuf, uint cbBufSize, IntPtr pcbBlobSize);
            int GetAllocatedBlob([In] ref Guid guidKey, out IntPtr ppBuf, out uint pcbSize);
            int GetUnknown([In] ref Guid guidKey, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
            int SetItem([In] ref Guid guidKey, IntPtr Value);
            int DeleteItem([In] ref Guid guidKey);
            int DeleteAllItems();
            int SetUINT32([In] ref Guid guidKey, uint unValue);
            int SetUINT64([In] ref Guid guidKey, ulong unValue);
            int SetDouble([In] ref Guid guidKey, double fValue);
            int SetGUID([In] ref Guid guidKey, [In] ref Guid guidValue);
            int SetString([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.LPWStr)] string wszValue);
            int SetBlob([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] pBuf, uint cbBufSize);
            int SetUnknown([In] ref Guid guidKey, [In, MarshalAs(UnmanagedType.IUnknown)] object pUnknown);
            int LockStore();
            int UnlockStore();
            int GetCount(out uint pcItems);
            int GetItemByIndex(uint unIndex, out Guid pguidKey, IntPtr pValue);
            int CopyAllItems(IMFAttributes pDest);

            // IMFSample methods
            int GetSampleFlags(out uint pdwSampleFlags);
            int SetSampleFlags(uint dwSampleFlags);
            int GetSampleTime(out long phnsSampleTime);
            int SetSampleTime(long hnsSampleTime);
            int GetSampleDuration(out long phnsSampleDuration);
            int SetSampleDuration(long hnsSampleDuration);
            int GetBufferCount(out uint pdwBufferCount);
            int GetBufferByIndex(uint dwIndex, out IMFMediaBuffer ppBuffer);
            int ConvertToContiguousBuffer(out IMFMediaBuffer ppBuffer);
            int AddBuffer(IMFMediaBuffer pBuffer);
            int RemoveBufferByIndex(uint dwIndex);
            int RemoveAllBuffers();
            int GetTotalLength(out uint pcbTotalLength);
            int CopyToBuffer(IMFMediaBuffer pBuffer);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d")]
        private interface IMFSinkWriter
        {
            int AddStream(IMFMediaType pTargetMediaType, out uint pdwStreamIndex);
            int SetInputMediaType(uint dwStreamIndex, IMFMediaType pInputMediaType, IMFAttributes pEncodingParameters);
            int BeginWriting();
            int WriteSample(uint dwStreamIndex, IMFSample pSample);
            int SendStreamTick(uint dwStreamIndex, long llTimestamp);
            int PlaceMarker(uint dwStreamIndex, IntPtr pvContext);
            int NotifyEndOfSegment(uint dwStreamIndex);
            int Flush(uint dwStreamIndex);
            int Finalize_();
            int GetServiceForStream(uint dwStreamIndex, [In] ref Guid guidService, [In] ref Guid riid, out IntPtr ppvObject);
            int GetStatistics(uint dwStreamIndex, IntPtr pStats);
        }

        private static ulong Pack2UInt32AsUInt64(uint high, uint low)
        {
            return ((ulong)high << 32) | low;
        }

        public static void WriteMp4WithAudio(
            string outMp4Path,
            int width,
            int height,
            int fps,
            int totalFrames,
            Func<int, Bitmap> renderFrameBitmapCallback,
            string mainAudioWavPath,
            double introSilenceSec,
            double outroSilenceSec,
            Action<int, int> progressCallback)
        {
            // H.264 requires even width and height
            int encW = (width & ~1);
            int encH = (height & ~1);
            int safeFps = Math.Max(1, fps);

            if (File.Exists(outMp4Path))
            {
                try { File.Delete(outMp4Path); } catch { }
            }

            int hr = MFStartup(MF_VERSION, MFSTARTUP_NOSOCKET);
            if (hr < 0) Marshal.ThrowExceptionForHR(hr);

            IMFSinkWriter sinkWriter = null;
            try
            {
                IMFAttributes attr = null;
                MFCreateAttributes(out attr, 1);
                if (attr != null)
                {
                    Guid hwKey = MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS;
                    attr.SetUINT32(ref hwKey, 1);
                }

                hr = MFCreateSinkWriterFromURL(outMp4Path, IntPtr.Zero, attr, out sinkWriter);
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                // 1. Configure Video Output Stream (H.264 / AVC1)
                IMFMediaType videoOutType;
                MFCreateMediaType(out videoOutType);
                Guid majorVid = MFMediaType_Video;
                Guid subH264 = MFVideoFormat_H264;
                Guid kMajor = MF_MT_MAJOR_TYPE;
                Guid kSub = MF_MT_SUBTYPE;
                Guid kBitrate = MF_MT_AVG_BITRATE;
                Guid kInterlace = MF_MT_INTERLACE_MODE;
                Guid kFrameSize = MF_MT_FRAME_SIZE;
                Guid kFrameRate = MF_MT_FRAME_RATE;
                Guid kAspect = MF_MT_PIXEL_ASPECT_RATIO;

                videoOutType.SetGUID(ref kMajor, ref majorVid);
                videoOutType.SetGUID(ref kSub, ref subH264);
                // High quality bitrate (e.g. ~5 Mbps for 720p, ~8 Mbps for 1080p)
                uint targetBitrate = (uint)Math.Max(2500000, encW * encH * 4);
                videoOutType.SetUINT32(ref kBitrate, targetBitrate);
                videoOutType.SetUINT32(ref kInterlace, 2); // MFVideoInterlace_Progressive = 2
                videoOutType.SetUINT64(ref kFrameSize, Pack2UInt32AsUInt64((uint)encW, (uint)encH));
                videoOutType.SetUINT64(ref kFrameRate, Pack2UInt32AsUInt64((uint)safeFps, 1));
                videoOutType.SetUINT64(ref kAspect, Pack2UInt32AsUInt64(1, 1));

                uint videoStreamIndex;
                hr = sinkWriter.AddStream(videoOutType, out videoStreamIndex);
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                // 2. Configure Video Input Media Type (RGB32 bottom-up)
                IMFMediaType videoInType;
                MFCreateMediaType(out videoInType);
                Guid subRgb32 = MFVideoFormat_RGB32;
                videoInType.SetGUID(ref kMajor, ref majorVid);
                videoInType.SetGUID(ref kSub, ref subRgb32);
                videoInType.SetUINT32(ref kInterlace, 2);
                videoInType.SetUINT64(ref kFrameSize, Pack2UInt32AsUInt64((uint)encW, (uint)encH));
                videoInType.SetUINT64(ref kFrameRate, Pack2UInt32AsUInt64((uint)safeFps, 1));
                videoInType.SetUINT64(ref kAspect, Pack2UInt32AsUInt64(1, 1));

                hr = sinkWriter.SetInputMediaType(videoStreamIndex, videoInType, null);
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                // 3. Optional Audio Stream (16-bit PCM -> AAC)
                ushort channels = 1;
                uint sampleRate = 44100;
                ushort bitsPerSample = 16;
                byte[] rawMainPcm = null;
                bool hasAudio = RiffAviMuxer.ParseWavFile(mainAudioWavPath, out channels, out sampleRate, out bitsPerSample, out rawMainPcm);
                byte[] fullPcm = null;
                int blockAlign = channels * (bitsPerSample / 8);
                int bytesPerSec = (int)sampleRate * blockAlign;
                uint audioStreamIndex = 0;
                bool audioStreamAdded = false;

                if (hasAudio && rawMainPcm != null && rawMainPcm.Length > 0 && (sampleRate == 44100 || sampleRate == 48000))
                {
                    try
                    {
                        int introBytes = ((int)Math.Round(introSilenceSec * sampleRate)) * blockAlign;
                        int outroBytes = ((int)Math.Round(outroSilenceSec * sampleRate)) * blockAlign;
                        int totalDurationBytes = ((int)Math.Ceiling((double)totalFrames / safeFps * sampleRate)) * blockAlign;
                        fullPcm = new byte[Math.Max(totalDurationBytes, introBytes + rawMainPcm.Length + outroBytes)];
                        Buffer.BlockCopy(rawMainPcm, 0, fullPcm, introBytes, Math.Min(rawMainPcm.Length, fullPcm.Length - introBytes));

                        IMFMediaType audioOutType;
                        MFCreateMediaType(out audioOutType);
                        Guid majorAud = MFMediaType_Audio;
                        Guid subAac = MFAudioFormat_AAC;
                        Guid kCh = MF_MT_AUDIO_NUM_CHANNELS;
                        Guid kSr = MF_MT_AUDIO_SAMPLES_PER_SECOND;
                        Guid kBps = MF_MT_AUDIO_BITS_PER_SAMPLE;
                        Guid kAvgBytes = MF_MT_AUDIO_AVG_BYTES_PER_SECOND;
                        Guid kAlign = MF_MT_AUDIO_BLOCK_ALIGNMENT;

                        audioOutType.SetGUID(ref kMajor, ref majorAud);
                        audioOutType.SetGUID(ref kSub, ref subAac);
                        audioOutType.SetUINT32(ref kCh, channels);
                        audioOutType.SetUINT32(ref kSr, sampleRate);
                        audioOutType.SetUINT32(ref kBps, 16);
                        audioOutType.SetUINT32(ref kAvgBytes, 16000); // 128 kbps AAC

                        if (sinkWriter.AddStream(audioOutType, out audioStreamIndex) >= 0)
                        {
                            IMFMediaType audioInType;
                            MFCreateMediaType(out audioInType);
                            Guid subPcm = MFAudioFormat_PCM;
                            audioInType.SetGUID(ref kMajor, ref majorAud);
                            audioInType.SetGUID(ref kSub, ref subPcm);
                            audioInType.SetUINT32(ref kCh, channels);
                            audioInType.SetUINT32(ref kSr, sampleRate);
                            audioInType.SetUINT32(ref kBps, bitsPerSample);
                            audioInType.SetUINT32(ref kAlign, (uint)blockAlign);
                            audioInType.SetUINT32(ref kAvgBytes, (uint)bytesPerSec);

                            if (sinkWriter.SetInputMediaType(audioStreamIndex, audioInType, null) >= 0)
                            {
                                audioStreamAdded = true;
                            }
                        }
                    }
                    catch
                    {
                        audioStreamAdded = false;
                    }
                }

                // 4. Begin Writing MP4
                hr = sinkWriter.BeginWriting();
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                long frameDurationHns = 10000000L / safeFps; // 100-nanosecond units
                uint frameByteCount = (uint)(encW * encH * 4);
                byte[] flippedRgbBuffer = new byte[frameByteCount];
                int dstStride = encW * 4;

                for (int f = 0; f < totalFrames; f++)
                {
                    long sampleTimeHns = f * frameDurationHns;

                    using (Bitmap bmp = renderFrameBitmapCallback(f))
                    {
                        // Lock bitmap as 32bppArgb and copy bottom-up into Media Foundation RGB32 buffer
                        Rectangle rect = new Rectangle(0, 0, Math.Min(encW, bmp.Width), Math.Min(encH, bmp.Height));
                        BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        try
                        {
                            int copyBytesPerRow = Math.Min(dstStride, Math.Abs(bd.Stride));
                            for (int y = 0; y < rect.Height; y++)
                            {
                                // MFVideoFormat_RGB32 in Media Foundation SinkWriter expects bottom-up row order by default
                                IntPtr srcRow = IntPtr.Add(bd.Scan0, y * bd.Stride);
                                int dstRowOffset = (encH - 1 - y) * dstStride;
                                Marshal.Copy(srcRow, flippedRgbBuffer, dstRowOffset, copyBytesPerRow);
                            }
                        }
                        finally
                        {
                            bmp.UnlockBits(bd);
                        }
                    }

                    IMFMediaBuffer mediaBuffer;
                    hr = MFCreateMemoryBuffer(frameByteCount, out mediaBuffer);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                    IntPtr pData;
                    uint cbMax, cbCur;
                    hr = mediaBuffer.Lock(out pData, out cbMax, out cbCur);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                    Marshal.Copy(flippedRgbBuffer, 0, pData, (int)frameByteCount);
                    mediaBuffer.Unlock();
                    mediaBuffer.SetCurrentLength(frameByteCount);

                    IMFSample sample;
                    MFCreateSample(out sample);
                    sample.AddBuffer(mediaBuffer);
                    sample.SetSampleTime(sampleTimeHns);
                    sample.SetSampleDuration(frameDurationHns);

                    hr = sinkWriter.WriteSample(videoStreamIndex, sample);
                    if (hr < 0) Marshal.ThrowExceptionForHR(hr);

                    Marshal.ReleaseComObject(sample);
                    Marshal.ReleaseComObject(mediaBuffer);

                    if (progressCallback != null && (f % 3 == 0 || f == totalFrames - 1))
                    {
                        progressCallback(f + 1, totalFrames);
                    }
                }

                // 5. Write Audio Samples if audio stream is active
                if (audioStreamAdded && fullPcm != null && fullPcm.Length > 0)
                {
                    int chunkBytes = bytesPerSec / 2; // 0.5 sec chunks
                    chunkBytes -= (chunkBytes % blockAlign);
                    if (chunkBytes <= 0) chunkBytes = blockAlign * 1024;

                    int offset = 0;
                    while (offset < fullPcm.Length)
                    {
                        int len = Math.Min(chunkBytes, fullPcm.Length - offset);
                        long audioTimeHns = (long)Math.Round(((double)offset / bytesPerSec) * 10000000.0);
                        long audioDurHns = (long)Math.Round(((double)len / bytesPerSec) * 10000000.0);

                        IMFMediaBuffer audBuf;
                        if (MFCreateMemoryBuffer((uint)len, out audBuf) >= 0)
                        {
                            IntPtr pAud;
                            uint m1, c1;
                            if (audBuf.Lock(out pAud, out m1, out c1) >= 0)
                            {
                                Marshal.Copy(fullPcm, offset, pAud, len);
                                audBuf.Unlock();
                                audBuf.SetCurrentLength((uint)len);

                                IMFSample audSample;
                                if (MFCreateSample(out audSample) >= 0)
                                {
                                    audSample.AddBuffer(audBuf);
                                    audSample.SetSampleTime(audioTimeHns);
                                    audSample.SetSampleDuration(audioDurHns);
                                    sinkWriter.WriteSample(audioStreamIndex, audSample);
                                    Marshal.ReleaseComObject(audSample);
                                }
                            }
                            Marshal.ReleaseComObject(audBuf);
                        }
                        offset += len;
                    }
                }

                hr = sinkWriter.Finalize_();
                if (hr < 0) Marshal.ThrowExceptionForHR(hr);
            }
            finally
            {
                if (sinkWriter != null)
                {
                    try { Marshal.ReleaseComObject(sinkWriter); } catch { }
                }
                MFShutdown();
            }
        }
    }
}
