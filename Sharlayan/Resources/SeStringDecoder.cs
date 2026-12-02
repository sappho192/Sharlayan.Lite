namespace Sharlayan.Resources {
    using System;
    using System.Text;

    internal static class SeStringDecoder {
        private const byte PayloadStart = 0x02;
        private const byte PayloadEnd = 0x03;
        private const byte MacroNewLine = 0x10;
        private const byte MacroNonBreakingSpace = 0x1D;
        private const byte MacroSoftHyphen = 0x1F;
        private const byte MacroRuby = 0x4A;
        private const byte ExpressionString = 0xFF;
        private const int MaximumRecursionDepth = 8;

        private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static bool TryDecode(byte[] bytes, out string text) {
            if (bytes == null) {
                text = string.Empty;
                return false;
            }

            return TryDecode(bytes, 0, bytes.Length, out text);
        }

        internal static bool TryDecode(byte[] bytes, int offset, int count, out string text) {
            text = string.Empty;
            if (bytes == null || offset < 0 || count < 0 || offset > bytes.Length - count) {
                return false;
            }

            if (count == 0) {
                return true;
            }

            if (Array.IndexOf(bytes, PayloadStart, offset, count) < 0) {
                return TryDecodePlainUtf8(bytes, offset, count, out text);
            }

            StringBuilder output = new StringBuilder(count);
            if (!TryDecodeRange(bytes, offset, offset + count, 0, output)) {
                return false;
            }

            text = output.ToString();
            return true;
        }

        private static bool TryDecodeRange(
            byte[] bytes,
            int start,
            int end,
            int depth,
            StringBuilder output) {
            if (depth > MaximumRecursionDepth) {
                return false;
            }

            int plainStart = start;
            int index = start;
            while (index < end) {
                if (bytes[index] != PayloadStart) {
                    index++;
                    continue;
                }

                if (!TryAppendPlainUtf8(bytes, plainStart, index - plainStart, output)) {
                    return false;
                }

                if (!TryConsumePayload(bytes, index, end, depth, output, out int nextIndex)) {
                    return false;
                }

                index = nextIndex;
                plainStart = index;
            }

            return TryAppendPlainUtf8(bytes, plainStart, end - plainStart, output);
        }

        private static bool TryConsumePayload(
            byte[] bytes,
            int start,
            int end,
            int depth,
            StringBuilder output,
            out int nextIndex) {
            nextIndex = start;
            if (start + 3 >= end) {
                return false;
            }

            byte macroCode = bytes[start + 1];
            if (macroCode == 0) {
                return false;
            }

            int cursor = start + 2;
            if (!TryReadPackedUInt32(bytes, ref cursor, end, out uint payloadLength)) {
                return false;
            }

            int remainingAfterHeader = end - cursor;
            if (remainingAfterHeader < 1 || payloadLength > (uint)(remainingAfterHeader - 1)) {
                return false;
            }

            int dataStart = cursor;
            int dataEnd = dataStart + (int)payloadLength;
            if (bytes[dataEnd] != PayloadEnd) {
                return false;
            }

            switch (macroCode) {
                case MacroNewLine:
                    if (output != null) {
                        output.Append('\n');
                    }
                    break;
                case MacroNonBreakingSpace:
                    if (output != null) {
                        output.Append(' ');
                    }
                    break;
                case MacroSoftHyphen:
                    if (output != null) {
                        output.Append('-');
                    }
                    break;
                case MacroRuby:
                    if (!TryDecodeRubyPayload(bytes, dataStart, dataEnd, depth, output)) {
                        return false;
                    }
                    break;
            }

            nextIndex = dataEnd + 1;
            return true;
        }

        private static bool TryDecodeRubyPayload(
            byte[] bytes,
            int dataStart,
            int dataEnd,
            int depth,
            StringBuilder output) {
            int cursor = dataStart;
            if (!TryReadStringExpression(bytes, ref cursor, dataEnd, out int baseStart, out int baseLength)) {
                return false;
            }

            if (!TryDecodeRange(bytes, baseStart, baseStart + baseLength, depth + 1, output)) {
                return false;
            }

            if (cursor < dataEnd) {
                if (!TryReadStringExpression(bytes, ref cursor, dataEnd, out int rubyStart, out int rubyLength)) {
                    return false;
                }

                // Validate the furigana/ruby reading bytes without emitting them into the plain text.
                if (!TryDecodeRange(bytes, rubyStart, rubyStart + rubyLength, depth + 1, null)) {
                    return false;
                }

                if (cursor != dataEnd) {
                    return false;
                }
            }

            return true;
        }

        private static bool TryReadStringExpression(
            byte[] bytes,
            ref int cursor,
            int end,
            out int stringStart,
            out int stringLength) {
            stringStart = 0;
            stringLength = 0;
            if (cursor >= end || bytes[cursor] != ExpressionString) {
                return false;
            }

            cursor++;
            if (!TryReadPackedUInt32(bytes, ref cursor, end, out uint length)) {
                return false;
            }

            if (length > (uint)(end - cursor)) {
                return false;
            }

            stringStart = cursor;
            stringLength = (int)length;
            cursor += stringLength;
            return true;
        }

        private static bool TryReadPackedUInt32(
            byte[] bytes,
            ref int cursor,
            int end,
            out uint value) {
            value = 0;
            if (cursor >= end) {
                return false;
            }

            byte marker = bytes[cursor++];
            if (marker >= 0x01 && marker <= 0xCF) {
                value = (uint)(marker - 1);
                return true;
            }

            if (marker >= 0xF0 && marker <= 0xFE) {
                int mask = (marker + 1) & 0x0F;
                uint result = 0;
                for (int shift = 24, bit = 8; bit != 0; shift -= 8, bit >>= 1) {
                    if ((mask & bit) != 0) {
                        if (cursor >= end) {
                            return false;
                        }

                        result |= (uint)bytes[cursor++] << shift;
                    }
                }

                value = result;
                return true;
            }

            return false;
        }

        private static bool TryAppendPlainUtf8(
            byte[] bytes,
            int offset,
            int count,
            StringBuilder output) {
            if (count == 0) {
                return true;
            }

            if (!TryDecodePlainUtf8(bytes, offset, count, out string segment)) {
                return false;
            }

            if (output != null) {
                output.Append(segment);
            }

            return true;
        }

        private static bool TryDecodePlainUtf8(
            byte[] bytes,
            int offset,
            int count,
            out string value) {
            try {
                value = StrictUtf8.GetString(bytes, offset, count);
                return true;
            }
            catch (DecoderFallbackException) {
                value = string.Empty;
                return false;
            }
        }
    }
}
