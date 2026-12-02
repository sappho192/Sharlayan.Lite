namespace Sharlayan.Tests.Resources {
    using System;
    using System.Collections.Generic;
    using System.Text;

    using Sharlayan.Resources;

    using Xunit;

    public sealed class SeStringDecoderTests {
        [Fact]
        public void DecodesJapaneseRubyPayloadPreservingBaseTextAndStrippingFurigana() {
            byte[] raw = BuildJapaneseRubyDialogue(
                "ここは「",
                "八分儀広場",
                "はちぶんぎひろば",
                "」。\u0002\u0010\u0001\u0003今や航海には必須になっている道具、");

            Assert.True(SeStringDecoder.TryDecode(raw, out string decoded));
            Assert.Equal("ここは「八分儀広場」。\n今や航海には必須になっている道具、", decoded);
        }

        [Fact]
        public void DecodesNestedFormattingInsideRubyAndMultiBytePackedLengths() {
            // Color macro (0x48 UIForeground) with multi-byte integer expression 0xF2 0x02 0xD2 (722)
            // wrapped around a Ruby payload, plus SoftHyphen (0x1F) and NonBreakingSpace (0x1D).
            List<byte> bytes = new List<byte>();
            bytes.AddRange(BuildPayload(0x48, new byte[] { 0xF2, 0x02, 0xD2 }));
            bytes.AddRange(BuildRubyPayload("星海", "せいかい"));
            bytes.AddRange(BuildPayload(0x48, new byte[] { 0x01 }));
            bytes.AddRange(Encoding.UTF8.GetBytes(" Radz"));
            bytes.AddRange(BuildPayload(0x1F, Array.Empty<byte>()));
            bytes.AddRange(Encoding.UTF8.GetBytes("at"));
            bytes.AddRange(BuildPayload(0x1F, Array.Empty<byte>()));
            bytes.AddRange(Encoding.UTF8.GetBytes("Han"));
            bytes.AddRange(BuildPayload(0x1D, Array.Empty<byte>()));
            bytes.AddRange(Encoding.UTF8.GetBytes("End"));

            Assert.True(SeStringDecoder.TryDecode(bytes.ToArray(), out string decoded));
            Assert.Equal("星海 Radz-at-Han End", decoded);
        }

        [Fact]
        public void DecodesLargeRubyPayloadUsingMultiByteLengthExpression() {
            string baseText = new string('あ', 40); // 120 UTF-8 bytes
            string rubyText = new string('い', 40); // 120 UTF-8 bytes -> total payload > 206 bytes (0xF0 length)
            byte[] raw = BuildRubyPayload(baseText, rubyText);

            Assert.True(SeStringDecoder.TryDecode(raw, out string decoded));
            Assert.Equal(baseText, decoded);
        }

        [Fact]
        public void RejectsInvalidUtf8AndMalformedSeStringPayloads() {
            // Invalid UTF-8 in plain text
            Assert.False(SeStringDecoder.TryDecode(new byte[] { 0xC3, 0x28 }, out _));
            // Unterminated payload (missing 0x03)
            Assert.False(SeStringDecoder.TryDecode(new byte[] { 0x02, 0x10, 0x01, 0x41 }, out _));
            // Truncated payload length
            Assert.False(SeStringDecoder.TryDecode(new byte[] { 0x02, 0x48, 0x05, 0x01, 0x03 }, out _));
            // Invalid UTF-8 inside Ruby base text
            byte[] badRuby = BuildPayload(0x4A, new byte[] { 0xFF, 0x03, 0xC3, 0x28, 0xFF, 0x02, 0x61 });
            Assert.False(SeStringDecoder.TryDecode(badRuby, out _));
            // Invalid UTF-8 inside Ruby reading text
            byte[] badFurigana = BuildPayload(0x4A, new byte[] { 0xFF, 0x02, 0x61, 0xFF, 0x03, 0xC3, 0x28 });
            Assert.False(SeStringDecoder.TryDecode(badFurigana, out _));
        }

        internal static byte[] BuildJapaneseRubyDialogue(
            string prefix,
            string baseText,
            string rubyText,
            string suffix) {
            List<byte> bytes = new List<byte>();
            bytes.AddRange(Encoding.UTF8.GetBytes(prefix));
            bytes.AddRange(BuildRubyPayload(baseText, rubyText));
            bytes.AddRange(Encoding.UTF8.GetBytes(suffix));
            return bytes.ToArray();
        }

        internal static byte[] BuildRubyPayload(string baseText, string rubyText) {
            List<byte> body = new List<byte>();
            AppendStringExpression(body, Encoding.UTF8.GetBytes(baseText));
            AppendStringExpression(body, Encoding.UTF8.GetBytes(rubyText));
            return BuildPayload(0x4A, body.ToArray());
        }

        internal static byte[] BuildPayload(byte macroCode, byte[] data) {
            List<byte> bytes = new List<byte> { 0x02, macroCode };
            AppendPackedUInt32(bytes, (uint)data.Length);
            bytes.AddRange(data);
            bytes.Add(0x03);
            return bytes.ToArray();
        }

        private static void AppendStringExpression(List<byte> target, byte[] utf8Bytes) {
            target.Add(0xFF);
            AppendPackedUInt32(target, (uint)utf8Bytes.Length);
            target.AddRange(utf8Bytes);
        }

        private static void AppendPackedUInt32(List<byte> target, uint value) {
            if (value <= 0xCE) {
                target.Add((byte)(value + 1));
                return;
            }

            byte b3 = (byte)((value >> 24) & 0xFF);
            byte b2 = (byte)((value >> 16) & 0xFF);
            byte b1 = (byte)((value >> 8) & 0xFF);
            byte b0 = (byte)(value & 0xFF);
            int mask = (b3 != 0 ? 8 : 0) | (b2 != 0 ? 4 : 0) | (b1 != 0 ? 2 : 0) | (b0 != 0 ? 1 : 0);
            target.Add((byte)(0xEF + mask));
            if (b3 != 0) target.Add(b3);
            if (b2 != 0) target.Add(b2);
            if (b1 != 0) target.Add(b1);
            if (b0 != 0) target.Add(b0);
        }
    }
}
