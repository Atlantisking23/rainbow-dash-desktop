using System;
using System.IO;

namespace RainbowDashDesktop
{
    internal enum ZstdDecodeStatus
    {
        Ok,
        NeedMoreInput,
        InvalidData
    }

    internal static class ZstdDecoder
    {
        private const uint StandardMagic = 0xFD2FB528u;
        private const uint SkippableMagicMask = 0xFFFFFFF0u;
        private const uint SkippableMagicBase = 0x184D2A50u;
        private const int MaxBlockSize = 128 * 1024;
        private const int MaxOutputBytes = 32 * 1024 * 1024;
        private const int MaxSkippableBytes = 32 * 1024 * 1024;
        private const int MaxHuffmanLog = 11;
        private const int MaxHuffmanWeightLog = 6;
        private const int MaxLlLog = 9;
        private const int MaxOfLog = 8;
        private const int MaxMlLog = 9;

        private static readonly int[] LlBaseline = new int[]
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 18, 20, 22, 24, 28, 32, 40, 48, 64, 128, 256, 512, 1024, 2048, 4096,
            8192, 16384, 32768, 65536
        };

        private static readonly int[] LlExtraBits = new int[]
        {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 2, 2, 3, 3, 4, 6, 7, 8, 9, 10, 11, 12,
            13, 14, 15, 16
        };

        private static readonly int[] MlBaseline = new int[]
        {
            3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18,
            19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34,
            35, 37, 39, 41, 43, 47, 51, 59, 67, 83, 99, 131, 259, 515, 1027, 2051,
            4099, 8195, 16387, 32771, 65539
        };

        private static readonly int[] MlExtraBits = new int[]
        {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            1, 1, 1, 1, 2, 2, 3, 3, 4, 4, 5, 7, 8, 9, 10, 11,
            12, 13, 14, 15, 16
        };

        private static readonly int[] PredefinedLlDist = new int[]
        {
            4, 3, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 1, 1, 1,
            2, 2, 2, 2, 2, 2, 2, 2, 2, 3, 2, 1, 1, 1, 1, 1,
            -1, -1, -1, -1
        };

        private static readonly int[] PredefinedMlDist = new int[]
        {
            1, 4, 3, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, -1, -1,
            -1, -1, -1, -1, -1
        };

        private static readonly int[] PredefinedOfDist = new int[]
        {
            1, 1, 1, 1, 1, 1, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1,
            1, 1, 1, 1, 1, 1, 1, 1, -1, -1, -1, -1, -1
        };

        private static readonly FseTable PredefinedLlTable = BuildFseTable(PredefinedLlDist, PredefinedLlDist.Length, 6);
        private static readonly FseTable PredefinedMlTable = BuildFseTable(PredefinedMlDist, PredefinedMlDist.Length, 6);
        private static readonly FseTable PredefinedOfTable = BuildFseTable(PredefinedOfDist, PredefinedOfDist.Length, 5);

        private sealed class FseTable
        {
            internal int AccuracyLog;
            internal byte[] Symbol;
            internal byte[] NumBits;
            internal int[] Baseline;
        }

        private sealed class HuffmanTable
        {
            internal int MaxBits;
            internal byte[] Symbol;
            internal byte[] NumBits;
        }

        private sealed class FrameState
        {
            internal int Rep1 = 1;
            internal int Rep2 = 4;
            internal int Rep3 = 8;
            internal HuffmanTable Huffman;
            internal FseTable LlTable;
            internal FseTable OfTable;
            internal FseTable MlTable;
        }

        private struct ReverseBitReader
        {
            private readonly byte[] data;
            private readonly int start;
            private readonly int end;
            internal int BitsRemaining;

            internal ReverseBitReader(byte[] buffer, int offset, int length, out bool valid)
            {
                data = buffer;
                start = offset;
                end = offset + length;
                BitsRemaining = 0;
                valid = false;
                if (length <= 0) return;
                byte last = buffer[end - 1];
                if (last == 0) return;
                int topBit = HighBit32(last);
                BitsRemaining = ((length - 1) << 3) + topBit;
                valid = true;
            }

            internal bool TryReadBits(int count, out uint value)
            {
                if (count == 0)
                {
                    value = 0;
                    return true;
                }
                if (count > BitsRemaining)
                {
                    value = 0;
                    return false;
                }
                int newPos = BitsRemaining - count;
                int byteIdx = start + (newPos >> 3);
                int bitShift = newPos & 7;
                int bytesNeeded = (bitShift + count + 7) >> 3;
                ulong acc = 0;
                for (int i = 0; i < bytesNeeded && byteIdx + i < end; i++)
                {
                    acc |= ((ulong)data[byteIdx + i]) << (i << 3);
                }
                value = (uint)((acc >> bitShift) & ((1UL << count) - 1UL));
                BitsRemaining = newPos;
                return true;
            }

            internal int PeekPadded(int count)
            {
                int avail = BitsRemaining < count ? BitsRemaining : count;
                if (avail <= 0) return 0;
                int newPos = BitsRemaining - avail;
                int byteIdx = start + (newPos >> 3);
                int bitShift = newPos & 7;
                int bytesNeeded = (bitShift + avail + 7) >> 3;
                ulong acc = 0;
                for (int i = 0; i < bytesNeeded && byteIdx + i < end; i++)
                {
                    acc |= ((ulong)data[byteIdx + i]) << (i << 3);
                }
                int val = (int)((acc >> bitShift) & ((1UL << avail) - 1UL));
                if (avail < count) val <<= (count - avail);
                return val;
            }
        }

        internal static int FindNextFrameMagic(byte[] input, int startOffset)
        {
            if (input == null || input.Length < 4) return -1;
            int pos = startOffset < 0 ? 0 : startOffset;
            int limit = input.Length - 4;
            for (int i = pos; i <= limit; i++)
            {
                uint magic = ReadU32(input, i);
                if (magic == StandardMagic || (magic & SkippableMagicMask) == SkippableMagicBase)
                    return i;
            }
            return -1;
        }

        internal static int DecompressCompleteFrames(byte[] input, int offset, int length, Action<byte[]> onFrame)
        {
            if (input == null || offset < 0 || length <= 0 || offset > input.Length) return 0;
            int available = Math.Min(length, input.Length - offset);
            int consumed = 0;
            while (consumed < available)
            {
                byte[] frame;
                int frameConsumed;
                ZstdDecodeStatus status = TryDecompressFrame(input, offset + consumed, available - consumed, out frame, out frameConsumed);
                if (status != ZstdDecodeStatus.Ok || frameConsumed <= 0) break;
                consumed += frameConsumed;
                if (onFrame != null && frame != null && frame.Length > 0) onFrame(frame);
            }
            return consumed;
        }

        internal static byte[] DecompressAll(byte[] input)
        {
            if (input == null || input.Length == 0) return new byte[0];
            using (MemoryStream output = new MemoryStream())
            {
                int pos = 0;
                while (pos < input.Length)
                {
                    byte[] frame;
                    int consumed;
                    ZstdDecodeStatus status = TryDecompressFrame(input, pos, input.Length - pos, out frame, out consumed);
                    if (status == ZstdDecodeStatus.NeedMoreInput)
                        throw new InvalidDataException("Truncated Zstandard frame at byte offset " + pos + ".");
                    if (status != ZstdDecodeStatus.Ok || consumed <= 0)
                        throw new InvalidDataException("Invalid Zstandard frame at byte offset " + pos + ".");
                    if (frame != null && frame.Length > 0) output.Write(frame, 0, frame.Length);
                    pos += consumed;
                }
                return output.ToArray();
            }
        }

        internal static ZstdDecodeStatus TryDecompressFrame(byte[] input, int offset, int length, out byte[] output, out int bytesConsumed)
        {
            output = null;
            bytesConsumed = 0;
            if (input == null || offset < 0 || length < 0 || offset > input.Length || length > input.Length - offset)
                return ZstdDecodeStatus.InvalidData;
            if (length < 4) return ZstdDecodeStatus.NeedMoreInput;

            int end = offset + length;
            uint magic = ReadU32(input, offset);
            if ((magic & SkippableMagicMask) == SkippableMagicBase)
            {
                if (length < 8) return ZstdDecodeStatus.NeedMoreInput;
                uint skipSize = ReadU32(input, offset + 4);
                if (skipSize > (uint)MaxSkippableBytes) return ZstdDecodeStatus.InvalidData;
                if (length - 8 < (int)skipSize) return ZstdDecodeStatus.NeedMoreInput;
                output = new byte[0];
                bytesConsumed = 8 + (int)skipSize;
                return ZstdDecodeStatus.Ok;
            }
            if (magic != StandardMagic) return ZstdDecodeStatus.InvalidData;

            int pos = offset + 4;
            if (pos >= end) return ZstdDecodeStatus.NeedMoreInput;
            byte fhd = input[pos++];
            if ((fhd & 0x08) != 0) return ZstdDecodeStatus.InvalidData; // Reserved bit must be 0.

            int fcsFlag = (fhd >> 6) & 3;
            bool singleSegment = (fhd & 0x20) != 0;
            bool hasChecksum = (fhd & 0x04) != 0;
            int dictIdFlag = fhd & 3;

            ulong windowSize = 0;
            if (!singleSegment)
            {
                if (pos >= end) return ZstdDecodeStatus.NeedMoreInput;
                byte wd = input[pos++];
                int exponent = wd >> 3;
                int mantissa = wd & 7;
                int windowLog = 10 + exponent;
                ulong windowBase = 1UL << windowLog;
                windowSize = windowBase + ((windowBase >> 3) * (ulong)mantissa);
            }

            int dictIdSize = dictIdFlag == 0 ? 0 : dictIdFlag == 1 ? 1 : dictIdFlag == 2 ? 2 : 4;
            if (end - pos < dictIdSize) return ZstdDecodeStatus.NeedMoreInput;
            uint dictId = 0;
            if (dictIdSize == 1) dictId = input[pos];
            else if (dictIdSize == 2) dictId = ReadU16(input, pos);
            else if (dictIdSize == 4) dictId = ReadU32(input, pos);
            pos += dictIdSize;
            if (dictId != 0) return ZstdDecodeStatus.InvalidData;

            int fcsSize = fcsFlag == 0 ? (singleSegment ? 1 : 0) : fcsFlag == 1 ? 2 : fcsFlag == 2 ? 4 : 8;
            if (end - pos < fcsSize) return ZstdDecodeStatus.NeedMoreInput;
            bool hasContentSize = fcsSize > 0;
            ulong contentSize = 0;
            if (fcsSize == 1) contentSize = input[pos];
            else if (fcsSize == 2) contentSize = (ulong)ReadU16(input, pos) + 256UL;
            else if (fcsSize == 4) contentSize = ReadU32(input, pos);
            else if (fcsSize == 8) contentSize = ReadU64(input, pos);
            pos += fcsSize;

            if (hasContentSize && contentSize > (ulong)MaxOutputBytes) return ZstdDecodeStatus.InvalidData;
            if (singleSegment) windowSize = contentSize;

            int initialCap = hasContentSize && contentSize > 0
                ? (int)Math.Min(contentSize, (ulong)(256 * 1024))
                : 1024;
            byte[] outBuf = new byte[initialCap];
            int outLen = 0;
            FrameState state = new FrameState();

            bool lastBlock = false;
            while (!lastBlock)
            {
                if (end - pos < 3) return ZstdDecodeStatus.NeedMoreInput;
                int bh = input[pos] | (input[pos + 1] << 8) | (input[pos + 2] << 16);
                pos += 3;
                lastBlock = (bh & 1) != 0;
                int blockType = (bh >> 1) & 3;
                int blockSize = bh >> 3;

                if (blockType == 3) return ZstdDecodeStatus.InvalidData;

                if (blockType == 0)
                {
                    if (blockSize > MaxBlockSize) return ZstdDecodeStatus.InvalidData;
                    if (end - pos < blockSize) return ZstdDecodeStatus.NeedMoreInput;
                    if (outLen + blockSize > MaxOutputBytes) return ZstdDecodeStatus.InvalidData;
                    EnsureCapacity(ref outBuf, outLen + blockSize);
                    Buffer.BlockCopy(input, pos, outBuf, outLen, blockSize);
                    outLen += blockSize;
                    pos += blockSize;
                }
                else if (blockType == 1)
                {
                    if (blockSize > MaxBlockSize) return ZstdDecodeStatus.InvalidData;
                    if (end - pos < 1) return ZstdDecodeStatus.NeedMoreInput;
                    if (outLen + blockSize > MaxOutputBytes) return ZstdDecodeStatus.InvalidData;
                    byte value = input[pos++];
                    EnsureCapacity(ref outBuf, outLen + blockSize);
                    for (int i = 0; i < blockSize; i++) outBuf[outLen + i] = value;
                    outLen += blockSize;
                }
                else
                {
                    if (blockSize > MaxBlockSize) return ZstdDecodeStatus.InvalidData;
                    if (end - pos < blockSize) return ZstdDecodeStatus.NeedMoreInput;
                    if (!DecodeCompressedBlock(input, pos, blockSize, state, windowSize, ref outBuf, ref outLen))
                        return ZstdDecodeStatus.InvalidData;
                    pos += blockSize;
                }
            }

            if (hasChecksum)
            {
                if (end - pos < 4) return ZstdDecodeStatus.NeedMoreInput;
                pos += 4;
            }

            if (hasContentSize && (ulong)outLen != contentSize) return ZstdDecodeStatus.InvalidData;

            byte[] exact = new byte[outLen];
            if (outLen > 0) Buffer.BlockCopy(outBuf, 0, exact, 0, outLen);
            output = exact;
            bytesConsumed = pos - offset;
            return ZstdDecodeStatus.Ok;
        }

        private static bool DecodeCompressedBlock(
            byte[] input, int blockOffset, int blockLength, FrameState state, ulong windowSize,
            ref byte[] outBuf, ref int outLen)
        {
            if (blockLength <= 0) return false;
            int blockStartOut = outLen;
            int pos = blockOffset;
            int blockEnd = blockOffset + blockLength;

            byte[] literals;
            int litConsumed;
            if (!DecodeLiteralsSection(input, pos, blockEnd - pos, state, out literals, out litConsumed))
                return false;
            pos += litConsumed;
            if (pos >= blockEnd) return false;

            int numSequences;
            int b0 = input[pos++];
            if (b0 == 0)
            {
                numSequences = 0;
            }
            else if (b0 < 128)
            {
                numSequences = b0;
            }
            else if (b0 < 255)
            {
                if (pos >= blockEnd) return false;
                numSequences = ((b0 - 128) << 8) + input[pos++];
            }
            else
            {
                if (blockEnd - pos < 2) return false;
                numSequences = input[pos] + (input[pos + 1] << 8) + 0x7F00;
                pos += 2;
            }

            if (numSequences == 0)
            {
                if (pos != blockEnd) return false;
                if (literals.Length > MaxBlockSize) return false;
                if (outLen + literals.Length > MaxOutputBytes) return false;
                EnsureCapacity(ref outBuf, outLen + literals.Length);
                if (literals.Length > 0) Buffer.BlockCopy(literals, 0, outBuf, outLen, literals.Length);
                outLen += literals.Length;
                return true;
            }

            if (pos >= blockEnd) return false;
            byte modes = input[pos++];
            if ((modes & 3) != 0) return false; // Reserved bits must be 0.

            int llMode = (modes >> 6) & 3;
            int ofMode = (modes >> 4) & 3;
            int mlMode = (modes >> 2) & 3;

            FseTable llTable;
            if (!ResolveSequenceTable(input, ref pos, blockEnd, llMode, PredefinedLlTable, state.LlTable, MaxLlLog, 35, out llTable))
                return false;
            FseTable ofTable;
            if (!ResolveSequenceTable(input, ref pos, blockEnd, ofMode, PredefinedOfTable, state.OfTable, MaxOfLog, 31, out ofTable))
                return false;
            FseTable mlTable;
            if (!ResolveSequenceTable(input, ref pos, blockEnd, mlMode, PredefinedMlTable, state.MlTable, MaxMlLog, 52, out mlTable))
                return false;

            state.LlTable = llTable;
            state.OfTable = ofTable;
            state.MlTable = mlTable;

            bool bitsValid;
            ReverseBitReader bits = new ReverseBitReader(input, pos, blockEnd - pos, out bitsValid);
            if (!bitsValid) return false;

            uint llStateU, ofStateU, mlStateU;
            if (!bits.TryReadBits(llTable.AccuracyLog, out llStateU)) return false;
            if (!bits.TryReadBits(ofTable.AccuracyLog, out ofStateU)) return false;
            if (!bits.TryReadBits(mlTable.AccuracyLog, out mlStateU)) return false;
            int llState = (int)llStateU;
            int ofState = (int)ofStateU;
            int mlState = (int)mlStateU;

            int litPos = 0;
            int litLen = literals.Length;

            for (int i = 0; i < numSequences; i++)
            {
                int ofCode = ofTable.Symbol[ofState];
                int mlCode = mlTable.Symbol[mlState];
                int llCode = llTable.Symbol[llState];
                if (ofCode > 31 || mlCode >= MlBaseline.Length || llCode >= LlBaseline.Length) return false;

                uint ofExtra;
                if (!bits.TryReadBits(ofCode, out ofExtra)) return false;
                uint ofValue = (1u << ofCode) + ofExtra;

                uint mlExtra;
                if (!bits.TryReadBits(MlExtraBits[mlCode], out mlExtra)) return false;
                int matchLen = MlBaseline[mlCode] + (int)mlExtra;

                uint llExtra;
                if (!bits.TryReadBits(LlExtraBits[llCode], out llExtra)) return false;
                int literalLen = LlBaseline[llCode] + (int)llExtra;

                if (i < numSequences - 1)
                {
                    uint llUpdate, mlUpdate, ofUpdate;
                    if (!bits.TryReadBits(llTable.NumBits[llState], out llUpdate)) return false;
                    if (!bits.TryReadBits(mlTable.NumBits[mlState], out mlUpdate)) return false;
                    if (!bits.TryReadBits(ofTable.NumBits[ofState], out ofUpdate)) return false;
                    llState = llTable.Baseline[llState] + (int)llUpdate;
                    mlState = mlTable.Baseline[mlState] + (int)mlUpdate;
                    ofState = ofTable.Baseline[ofState] + (int)ofUpdate;
                }

                int offset;
                if (ofValue > 3u)
                {
                    uint rawOffset = ofValue - 3u;
                    if (rawOffset > (uint)Int32.MaxValue) return false;
                    offset = (int)rawOffset;
                    state.Rep3 = state.Rep2;
                    state.Rep2 = state.Rep1;
                    state.Rep1 = offset;
                }
                else if (literalLen == 0)
                {
                    if (ofValue == 1u)
                    {
                        offset = state.Rep2;
                        state.Rep2 = state.Rep1;
                        state.Rep1 = offset;
                    }
                    else if (ofValue == 2u)
                    {
                        offset = state.Rep3;
                        state.Rep3 = state.Rep2;
                        state.Rep2 = state.Rep1;
                        state.Rep1 = offset;
                    }
                    else
                    {
                        offset = state.Rep1 - 1;
                        if (offset <= 0) return false;
                        state.Rep3 = state.Rep2;
                        state.Rep2 = state.Rep1;
                        state.Rep1 = offset;
                    }
                }
                else
                {
                    if (ofValue == 1u)
                    {
                        offset = state.Rep1;
                    }
                    else if (ofValue == 2u)
                    {
                        offset = state.Rep2;
                        state.Rep2 = state.Rep1;
                        state.Rep1 = offset;
                    }
                    else
                    {
                        offset = state.Rep3;
                        state.Rep3 = state.Rep2;
                        state.Rep2 = state.Rep1;
                        state.Rep1 = offset;
                    }
                }

                if (literalLen < 0 || literalLen > litLen - litPos) return false;
                if (matchLen < 0) return false;
                int blockProduced = (outLen - blockStartOut) + literalLen + matchLen;
                if (blockProduced > MaxBlockSize) return false;
                if (outLen + literalLen + matchLen > MaxOutputBytes) return false;

                EnsureCapacity(ref outBuf, outLen + literalLen + matchLen);
                if (literalLen > 0)
                {
                    Buffer.BlockCopy(literals, litPos, outBuf, outLen, literalLen);
                    litPos += literalLen;
                    outLen += literalLen;
                }

                if (offset <= 0 || offset > outLen) return false;
                if (windowSize > 0 && (ulong)offset > windowSize) return false;

                int matchSrc = outLen - offset;
                if (offset >= matchLen)
                {
                    Buffer.BlockCopy(outBuf, matchSrc, outBuf, outLen, matchLen);
                    outLen += matchLen;
                }
                else
                {
                    for (int m = 0; m < matchLen; m++)
                    {
                        outBuf[outLen + m] = outBuf[matchSrc + m];
                    }
                    outLen += matchLen;
                }
            }

            if (bits.BitsRemaining != 0) return false;

            int remainingLit = litLen - litPos;
            if (remainingLit > 0)
            {
                if ((outLen - blockStartOut) + remainingLit > MaxBlockSize) return false;
                if (outLen + remainingLit > MaxOutputBytes) return false;
                EnsureCapacity(ref outBuf, outLen + remainingLit);
                Buffer.BlockCopy(literals, litPos, outBuf, outLen, remainingLit);
                outLen += remainingLit;
            }
            return true;
        }

        private static bool DecodeLiteralsSection(
            byte[] input, int offset, int length, FrameState state,
            out byte[] literals, out int consumed)
        {
            literals = null;
            consumed = 0;
            if (length < 1) return false;

            byte lh0 = input[offset];
            int litType = lh0 & 3;
            int sizeFormat = (lh0 >> 2) & 3;

            if (litType == 0 || litType == 1)
            {
                int regenSize;
                int headerSize;
                if (sizeFormat == 0 || sizeFormat == 2)
                {
                    headerSize = 1;
                    regenSize = lh0 >> 3;
                }
                else if (sizeFormat == 1)
                {
                    if (length < 2) return false;
                    headerSize = 2;
                    regenSize = (lh0 >> 4) + (input[offset + 1] << 4);
                }
                else
                {
                    if (length < 3) return false;
                    headerSize = 3;
                    regenSize = (lh0 >> 4) + (input[offset + 1] << 4) + (input[offset + 2] << 12);
                }

                if (regenSize > MaxBlockSize) return false;

                if (litType == 0)
                {
                    if (length - headerSize < regenSize) return false;
                    literals = new byte[regenSize];
                    if (regenSize > 0) Buffer.BlockCopy(input, offset + headerSize, literals, 0, regenSize);
                    consumed = headerSize + regenSize;
                    return true;
                }
                else
                {
                    if (length - headerSize < 1) return false;
                    byte val = input[offset + headerSize];
                    literals = new byte[regenSize];
                    for (int i = 0; i < regenSize; i++) literals[i] = val;
                    consumed = headerSize + 1;
                    return true;
                }
            }

            int streams;
            int headerBytes;
            int regeneratedSize;
            int compressedSize;

            if (sizeFormat == 0 || sizeFormat == 1)
            {
                if (length < 3) return false;
                headerBytes = 3;
                streams = sizeFormat == 0 ? 1 : 4;
                int v = input[offset] | (input[offset + 1] << 8) | (input[offset + 2] << 16);
                regeneratedSize = (v >> 4) & 0x3FF;
                compressedSize = (v >> 14) & 0x3FF;
            }
            else if (sizeFormat == 2)
            {
                if (length < 4) return false;
                headerBytes = 4;
                streams = 4;
                uint v = ReadU32(input, offset);
                regeneratedSize = (int)((v >> 4) & 0x3FFFu);
                compressedSize = (int)((v >> 18) & 0x3FFFu);
            }
            else
            {
                if (length < 5) return false;
                headerBytes = 5;
                streams = 4;
                ulong v = (ulong)input[offset]
                    | ((ulong)input[offset + 1] << 8)
                    | ((ulong)input[offset + 2] << 16)
                    | ((ulong)input[offset + 3] << 24)
                    | ((ulong)input[offset + 4] << 32);
                regeneratedSize = (int)((v >> 4) & 0x3FFFFUL);
                compressedSize = (int)((v >> 22) & 0x3FFFFUL);
            }

            if (regeneratedSize > MaxBlockSize) return false;
            if (length - headerBytes < compressedSize) return false;

            int payloadPos = offset + headerBytes;
            int payloadEnd = payloadPos + compressedSize;
            HuffmanTable huff;

            if (litType == 2)
            {
                int treeBytes;
                if (!DecodeHuffmanTree(input, payloadPos, payloadEnd - payloadPos, out huff, out treeBytes))
                    return false;
                state.Huffman = huff;
                payloadPos += treeBytes;
            }
            else
            {
                if (state.Huffman == null) return false;
                huff = state.Huffman;
            }

            literals = new byte[regeneratedSize];
            if (streams == 1)
            {
                if (!DecodeHuffmanStream(input, payloadPos, payloadEnd - payloadPos, huff, literals, 0, regeneratedSize))
                    return false;
            }
            else
            {
                if (payloadEnd - payloadPos < 6) return false;
                int s1 = ReadU16(input, payloadPos);
                int s2 = ReadU16(input, payloadPos + 2);
                int s3 = ReadU16(input, payloadPos + 4);
                payloadPos += 6;
                int totalStreamsLen = payloadEnd - payloadPos;
                if (s1 + s2 + s3 > totalStreamsLen) return false;
                int s4 = totalStreamsLen - s1 - s2 - s3;

                int chunk = (regeneratedSize + 3) / 4;
                int chunk4 = regeneratedSize - (3 * chunk);
                if (chunk4 < 0) return false;

                if (!DecodeHuffmanStream(input, payloadPos, s1, huff, literals, 0, chunk)) return false;
                if (!DecodeHuffmanStream(input, payloadPos + s1, s2, huff, literals, chunk, chunk)) return false;
                if (!DecodeHuffmanStream(input, payloadPos + s1 + s2, s3, huff, literals, chunk * 2, chunk)) return false;
                if (!DecodeHuffmanStream(input, payloadPos + s1 + s2 + s3, s4, huff, literals, chunk * 3, chunk4)) return false;
            }

            consumed = headerBytes + compressedSize;
            return true;
        }

        private static bool DecodeHuffmanTree(
            byte[] input, int offset, int length,
            out HuffmanTable table, out int consumed)
        {
            table = null;
            consumed = 0;
            if (length < 1) return false;

            byte headerByte = input[offset];
            byte[] weights = new byte[256];
            int numWeights = 0;

            if (headerByte >= 128)
            {
                numWeights = headerByte - 127;
                int byteLen = (numWeights + 1) >> 1;
                if (length - 1 < byteLen) return false;
                for (int i = 0; i < numWeights; i++)
                {
                    byte b = input[offset + 1 + (i >> 1)];
                    weights[i] = (i & 1) == 0 ? (byte)(b >> 4) : (byte)(b & 0x0F);
                }
                consumed = 1 + byteLen;
            }
            else
            {
                int compressedSize = headerByte;
                if (compressedSize == 0 || length - 1 < compressedSize) return false;
                int start = offset + 1;
                int end = start + compressedSize;

                int[] normCounts;
                int numSymbols;
                int accLog;
                int headerConsumed;
                if (!ReadFseDistribution(input, start, compressedSize, MaxHuffmanWeightLog, 12, out normCounts, out numSymbols, out accLog, out headerConsumed))
                    return false;
                if (headerConsumed >= compressedSize) return false;

                FseTable fse = BuildFseTable(normCounts, numSymbols, accLog);
                if (fse == null) return false;

                bool bitsValid;
                ReverseBitReader bits = new ReverseBitReader(input, start + headerConsumed, compressedSize - headerConsumed, out bitsValid);
                if (!bitsValid) return false;

                uint st1U, st2U;
                if (!bits.TryReadBits(fse.AccuracyLog, out st1U)) return false;
                if (!bits.TryReadBits(fse.AccuracyLog, out st2U)) return false;
                int st1 = (int)st1U;
                int st2 = (int)st2U;

                while (true)
                {
                    if (numWeights >= 255) return false;
                    weights[numWeights++] = fse.Symbol[st1];
                    uint b1;
                    if (!bits.TryReadBits(fse.NumBits[st1], out b1))
                    {
                        if (numWeights >= 255) return false;
                        weights[numWeights++] = fse.Symbol[st2];
                        break;
                    }
                    st1 = fse.Baseline[st1] + (int)b1;

                    if (numWeights >= 255) return false;
                    weights[numWeights++] = fse.Symbol[st2];
                    uint b2;
                    if (!bits.TryReadBits(fse.NumBits[st2], out b2))
                    {
                        if (numWeights >= 255) return false;
                        weights[numWeights++] = fse.Symbol[st1];
                        break;
                    }
                    st2 = fse.Baseline[st2] + (int)b2;
                }
                consumed = 1 + compressedSize;
            }

            if (numWeights <= 0 || numWeights > 255) return false;
            int weightSum = 0;
            for (int i = 0; i < numWeights; i++)
            {
                int w = weights[i];
                if (w > MaxHuffmanLog) return false;
                if (w > 0) weightSum += 1 << (w - 1);
            }
            if (weightSum <= 0) return false;

            int maxBits = HighBit32(weightSum) + 1;
            if (maxBits > MaxHuffmanLog) return false;
            int totalPower = 1 << maxBits;
            int leftOver = totalPower - weightSum;
            if (leftOver <= 0 || (leftOver & (leftOver - 1)) != 0) return false;
            int lastWeight = HighBit32(leftOver) + 1;
            if (lastWeight > MaxHuffmanLog) return false;

            weights[numWeights] = (byte)lastWeight;
            int totalSymbols = numWeights + 1;

            int[] rankCount = new int[MaxHuffmanLog + 1];
            for (int i = 0; i < totalSymbols; i++)
            {
                int w = weights[i];
                if (w > 0) rankCount[w]++;
            }

            int[] rankStart = new int[MaxHuffmanLog + 2];
            int idx = 0;
            for (int w = 1; w <= maxBits; w++)
            {
                rankStart[w] = idx;
                idx += rankCount[w] << (w - 1);
            }
            if (idx != totalPower) return false;

            byte[] symTable = new byte[totalPower];
            byte[] bitsTable = new byte[totalPower];
            for (int s = 0; s < totalSymbols; s++)
            {
                int w = weights[s];
                if (w == 0) continue;
                int span = 1 << (w - 1);
                int startSlot = rankStart[w];
                rankStart[w] = startSlot + span;
                byte nb = (byte)(maxBits + 1 - w);
                for (int k = 0; k < span; k++)
                {
                    symTable[startSlot + k] = (byte)s;
                    bitsTable[startSlot + k] = nb;
                }
            }

            table = new HuffmanTable { MaxBits = maxBits, Symbol = symTable, NumBits = bitsTable };
            return true;
        }

        private static bool DecodeHuffmanStream(
            byte[] input, int offset, int length, HuffmanTable table,
            byte[] output, int outOffset, int expectedLength)
        {
            if (expectedLength == 0)
            {
                return length == 0;
            }
            bool bitsValid;
            ReverseBitReader bits = new ReverseBitReader(input, offset, length, out bitsValid);
            if (!bitsValid) return false;

            int maxBits = table.MaxBits;
            byte[] symTable = table.Symbol;
            byte[] bitsTable = table.NumBits;
            int outEnd = outOffset + expectedLength;

            for (int p = outOffset; p < outEnd; p++)
            {
                int peek = bits.PeekPadded(maxBits);
                int nb = bitsTable[peek];
                if (nb == 0 || nb > bits.BitsRemaining) return false;
                output[p] = symTable[peek];
                bits.BitsRemaining -= nb;
            }
            return bits.BitsRemaining == 0;
        }

        private static bool ResolveSequenceTable(
            byte[] input, ref int pos, int end, int mode,
            FseTable predefined, FseTable previous, int maxAccLog, int maxSymbol,
            out FseTable resolved)
        {
            resolved = null;
            if (mode == 0)
            {
                resolved = predefined;
                return true;
            }
            if (mode == 1)
            {
                if (pos >= end) return false;
                byte sym = input[pos++];
                if (sym > maxSymbol) return false;
                resolved = new FseTable
                {
                    AccuracyLog = 0,
                    Symbol = new byte[] { sym },
                    NumBits = new byte[] { 0 },
                    Baseline = new int[] { 0 }
                };
                return true;
            }
            if (mode == 2)
            {
                int[] counts;
                int numSymbols;
                int accLog;
                int consumed;
                if (!ReadFseDistribution(input, pos, end - pos, maxAccLog, maxSymbol, out counts, out numSymbols, out accLog, out consumed))
                    return false;
                pos += consumed;
                resolved = BuildFseTable(counts, numSymbols, accLog);
                return resolved != null;
            }
            if (mode == 3)
            {
                if (previous == null) return false;
                resolved = previous;
                return true;
            }
            return false;
        }

        private static bool ReadFseDistribution(
            byte[] input, int offset, int length, int maxAccLog, int maxSymbol,
            out int[] counts, out int numSymbols, out int accuracyLog, out int bytesConsumed)
        {
            counts = null;
            numSymbols = 0;
            accuracyLog = 0;
            bytesConsumed = 0;
            if (length < 1) return false;

            int bitPos = 0;
            int totalBits = length << 3;
            if (totalBits < 4) return false;

            accuracyLog = (int)ReadForwardBits(input, offset, length, bitPos, 4) + 5;
            bitPos += 4;
            if (accuracyLog > maxAccLog) return false;

            int[] norm = new int[maxSymbol + 1];
            int remaining = (1 << accuracyLog) + 1;
            int threshold = 1 << accuracyLog;
            int bitCount = accuracyLog + 1;
            int symbol = 0;
            bool previousIs0 = false;

            while (remaining > 1 && symbol <= maxSymbol)
            {
                if (previousIs0)
                {
                    while (true)
                    {
                        if (bitPos + 2 > totalBits) return false;
                        int repeat = (int)ReadForwardBits(input, offset, length, bitPos, 2);
                        bitPos += 2;
                        symbol += repeat;
                        if (repeat < 3) break;
                        if (symbol > maxSymbol) return false;
                    }
                    if (symbol > maxSymbol) return false;
                }

                int max = (2 * threshold - 1) - remaining;
                int smallBits = bitCount - 1;
                int smallVal = (int)ReadForwardBits(input, offset, length, bitPos, smallBits);
                int count;
                if (smallVal < max)
                {
                    if (bitPos + smallBits > totalBits) return false;
                    count = smallVal;
                    bitPos += smallBits;
                }
                else
                {
                    if (bitPos + bitCount > totalBits) return false;
                    int val = (int)ReadForwardBits(input, offset, length, bitPos, bitCount);
                    if (val >= threshold) val -= max;
                    count = val;
                    bitPos += bitCount;
                }

                count -= 1;
                remaining -= count < 0 ? -count : count;
                if (remaining < 1) return false;
                norm[symbol++] = count;
                previousIs0 = count == 0;

                while (remaining < threshold)
                {
                    bitCount--;
                    threshold >>= 1;
                }
            }

            if (remaining != 1) return false;
            bytesConsumed = (bitPos + 7) >> 3;
            if (bytesConsumed > length) return false;

            counts = norm;
            numSymbols = symbol;
            return true;
        }

        private static FseTable BuildFseTable(int[] normCounts, int numSymbols, int accuracyLog)
        {
            int tableSize = 1 << accuracyLog;
            int tableMask = tableSize - 1;
            int step = (tableSize >> 1) + (tableSize >> 3) + 3;
            int highThreshold = tableSize - 1;

            byte[] symTable = new byte[tableSize];
            byte[] bitsTable = new byte[tableSize];
            int[] baseTable = new int[tableSize];
            int[] symbolNext = new int[numSymbols];

            for (int s = 0; s < numSymbols; s++)
            {
                if (normCounts[s] == -1)
                {
                    if (highThreshold < 0) return null;
                    symTable[highThreshold--] = (byte)s;
                    symbolNext[s] = 1;
                }
                else
                {
                    symbolNext[s] = normCounts[s];
                }
            }

            int position = 0;
            for (int s = 0; s < numSymbols; s++)
            {
                int count = normCounts[s];
                for (int i = 0; i < count; i++)
                {
                    symTable[position] = (byte)s;
                    do
                    {
                        position = (position + step) & tableMask;
                    }
                    while (position > highThreshold);
                }
            }
            if (position != 0) return null;

            for (int u = 0; u < tableSize; u++)
            {
                byte s = symTable[u];
                int nextState = symbolNext[s]++;
                if (nextState <= 0) return null;
                int nbBits = accuracyLog - HighBit32(nextState);
                bitsTable[u] = (byte)nbBits;
                baseTable[u] = (nextState << nbBits) - tableSize;
            }

            return new FseTable
            {
                AccuracyLog = accuracyLog,
                Symbol = symTable,
                NumBits = bitsTable,
                Baseline = baseTable
            };
        }

        private static uint ReadForwardBits(byte[] buffer, int baseOffset, int length, int bitPos, int count)
        {
            if (count <= 0) return 0;
            int byteIdx = baseOffset + (bitPos >> 3);
            int bitShift = bitPos & 7;
            int end = baseOffset + length;
            int bytesNeeded = (bitShift + count + 7) >> 3;
            ulong acc = 0;
            for (int i = 0; i < bytesNeeded && byteIdx + i < end; i++)
            {
                acc |= ((ulong)buffer[byteIdx + i]) << (i << 3);
            }
            return (uint)((acc >> bitShift) & ((1UL << count) - 1UL));
        }

        private static void EnsureCapacity(ref byte[] buffer, int required)
        {
            if (required <= buffer.Length) return;
            int next = buffer.Length < 1024 ? 1024 : buffer.Length;
            while (next < required)
            {
                if (next > MaxOutputBytes / 2) { next = MaxOutputBytes; break; }
                next <<= 1;
            }
            if (next < required) next = required;
            byte[] grown = new byte[next];
            Buffer.BlockCopy(buffer, 0, grown, 0, buffer.Length);
            buffer = grown;
        }

        private static int HighBit32(int value)
        {
            uint v = (uint)value;
            int r = 0;
            if ((v & 0xFFFF0000u) != 0) { v >>= 16; r += 16; }
            if ((v & 0x0000FF00u) != 0) { v >>= 8; r += 8; }
            if ((v & 0x000000F0u) != 0) { v >>= 4; r += 4; }
            if ((v & 0x0000000Cu) != 0) { v >>= 2; r += 2; }
            if ((v & 0x00000002u) != 0) { r += 1; }
            return r;
        }

        private static ushort ReadU16(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static uint ReadU32(byte[] buffer, int offset)
        {
            return (uint)buffer[offset]
                | ((uint)buffer[offset + 1] << 8)
                | ((uint)buffer[offset + 2] << 16)
                | ((uint)buffer[offset + 3] << 24);
        }

        private static ulong ReadU64(byte[] buffer, int offset)
        {
            return (ulong)ReadU32(buffer, offset) | ((ulong)ReadU32(buffer, offset + 4) << 32);
        }
    }
}
