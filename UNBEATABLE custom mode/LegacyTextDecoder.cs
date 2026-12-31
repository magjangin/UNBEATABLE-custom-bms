using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BmsToUnbeatable
{
    /// <summary>
    /// UTF-8이 아닌 옛 텍스트(Shift-JIS, CP949)를 읽습니다.
    ///
    /// 게임의 Mono에는 I18N.CJK.dll이 없어 <c>Encoding.GetEncoding(932)</c>·<c>(949)</c>가 NotSupportedException입니다
    /// (2026-12-27, 게임 폴더의 Mono 엔진만 띄워 확인). 그래서 Windows의 MultiByteToWideChar를 직접 부르고,
    /// kernel32가 없는 곳(리눅스 CI)에서만 .NET 인코딩을 씁니다.
    /// </summary>
    internal static class LegacyTextDecoder
    {
        private const int KoreanCodePage = 949;
        private const int JapaneseCodePage = 932;
        private const uint ErrorOnInvalidBytes = 8; // MB_ERR_INVALID_CHARS

        // CharSet을 빼면 char[]가 ANSI로 오가 글자가 모두 깨진다.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int MultiByteToWideChar(uint codePage, uint flags, byte[] bytes, int byteCount, [Out] char[] chars, int charCount);

        /// <summary>
        /// 올바른 UTF-8이 아닌 바이트를 읽습니다. 두 코드 페이지는 서로의 바이트를 오류 없이 엉뚱한 글자로 읽는 일이 흔해
        /// (한국어 → 반각 가타카나, 일본어 → "궠궘귞"), 그 언어에 거의 안 나오는 글자의 비율이 낮은 쪽을 고릅니다.
        /// 어느 쪽으로도 읽지 못하거나 몇 바이트만 깨진 UTF-8이면 null입니다.
        /// </summary>
        /// <param name="preferJapanese">비율이 같을 때 고를 쪽. BMS는 Shift-JIS가 관례, info.txt는 한국어.</param>
        public static string Decode(byte[] bytes, bool preferJapanese)
        {
            if (bytes == null || bytes.Length == 0 || LooksLikeDamagedUtf8(bytes))
                return null;

            double oddJapanese = OddRatioAsShiftJis(bytes), oddKorean = OddRatioAsCp949(bytes);
            bool japaneseFirst = oddJapanese == oddKorean ? preferJapanese : oddJapanese < oddKorean;
            return DecodeCodePage(japaneseFirst ? JapaneseCodePage : KoreanCodePage, bytes)
                ?? DecodeCodePage(japaneseFirst ? KoreanCodePage : JapaneseCodePage, bytes);
        }

        /// <summary>읽을 수 없는 바이트가 하나라도 있으면 null.</summary>
        private static string DecodeCodePage(int codePage, byte[] bytes)
        {
            try
            {
                var buffer = new char[bytes.Length]; // 글자 수는 바이트 수를 넘지 않는다
                int length = MultiByteToWideChar((uint)codePage, ErrorOnInvalidBytes, bytes, bytes.Length, buffer, buffer.Length);
                return length > 0 ? new string(buffer, 0, length) : null;
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException)
            {
                return DecodeWithoutWindows(codePage, bytes);
            }
        }

        private static string DecodeWithoutWindows(int codePage, byte[] bytes)
        {
            try
            {
                return Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException)
            {
                return null; // DecoderFallbackException도 ArgumentException이다
            }
        }

        /// <summary>
        /// UTF-8 파일의 몇 바이트만 깨진 것인지. 비ASCII 바이트의 4분의 3 넘게가 올바른 3바이트 이상 UTF-8 묶음(한글·가나·한자)이면 그렇게 본다.
        /// 이런 파일을 옛 코드 페이지로 읽으면 멀쩡한 글자까지 모두 깨진다.
        /// </summary>
        private static bool LooksLikeDamagedUtf8(byte[] bytes)
        {
            if (OddRatioAsCp949(bytes) == 0.0)
                return false; // 모두 흔한 한글이면 한국어

            int total = 0, valid = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                byte b = bytes[i];
                if (b < 0x80)
                    continue;
                int length = b >= 0xC2 && b <= 0xDF ? 2 : b >= 0xE0 && b <= 0xEF ? 3 : b >= 0xF0 && b <= 0xF4 ? 4 : 1;
                int matched = 1;
                while (matched < length && i + matched < bytes.Length && (bytes[i + matched] & 0xC0) == 0x80)
                    matched++;
                total += matched;
                if (length > 2 && matched == length)
                    valid += length;
                i += matched - 1;
            }
            return (long)valid * 4 > (long)total * 3;
        }

        /// <summary>Shift-JIS로 읽을 때 반각 가타카나가 되는 글자의 비율. 한국어 완성형은 한 음절이 반각 가타카나 두 글자로 바뀐다.</summary>
        private static double OddRatioAsShiftJis(byte[] bytes)
        {
            int total = 0, odd = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] < 0x80)
                    continue;
                total++;
                if (bytes[i] >= 0xA1 && bytes[i] <= 0xDF)
                    odd++;
                else
                    i++; // 2바이트 글자
            }
            return total == 0 ? 0.0 : (double)odd / total;
        }

        /// <summary>CP949로 읽을 때 확장 완성형(똠·뷁·궠…)이 되는 글자의 비율. Shift-JIS 가나·한자는 대부분 여기에 떨어진다.</summary>
        private static double OddRatioAsCp949(byte[] bytes)
        {
            int total = 0, odd = 0;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] < 0x80)
                    continue;
                total++;
                if (bytes[i] < 0xA1 || (i + 1 < bytes.Length && bytes[i + 1] < 0xA1))
                    odd++;
                i++; // CP949의 비ASCII는 모두 2바이트
            }
            return total == 0 ? 0.0 : (double)odd / total;
        }
    }
}
