// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Speech.Synthesis;

namespace SkyDiveSpeechBox
{
    internal static class Check
    {
        static void Assert(bool ok, string name)
        {
            if (!ok) throw new Exception("FAIL " + name);
        }

        [STAThread]
        static int Main()
        {
            try
            {
                string text;
                foreach (string bad in new[] { "", "   ", "？！", "验证码", "https://example.org",
                    "a@example.org", "123456", "API key", new string('人', 401) })
                    Assert(Policy.Validate(bad, out text) != null && text.Length == 0, "reject");
                Assert(Policy.Validate(" 你好\n世界 ", out text) == null && text == "你好 世界", "normalize");
                Assert(Policy.Validate(new string('人', 400), out text) == null, "length");
                char key;
                Assert(Policy.ParseKey(new string[0], out key) && key == 'J', "default");
                Assert(Policy.ParseKey(new[] { "--key", "k" }, out key) && key == 'K', "override");
                Assert(!Policy.ParseKey(new[] { "--key", "1" }, out key), "invalid");
                foreach (char k in "JK")
                {
                    string rule = Policy.Rule(k);
                    Assert(rule.Contains("Ctrl+Alt+" + k) && !rule.Contains("{KEY}") &&
                        rule.Contains("语音投递 · SkyDiveSpeechBox") && rule.Contains("焦点"), "persistent rule");
                }
                Console.WriteLine("PASS policy and shortcut parsing");
                using (var synth = new SpeechSynthesizer())
                using (var audio = new MemoryStream())
                {
                    var voices = Policy.Voices(synth);
                    Assert(voices.Length > 0, "no enabled desktop voice");
                    var voice = voices[0];
                    Console.WriteLine("Selected: " + voice.Culture.Name + " / " + voice.Name);
                    synth.SelectVoice(voice.Name);
                    synth.SetOutputToWaveStream(audio);
                    synth.Speak(voice.Culture.TwoLetterISOLanguageName == "zh" ? "你好，今天过得怎么样？" : "Hello");
                    synth.SetOutputToNull();
                    var bytes = audio.ToArray();
                    Assert(bytes.Length > 1024 && bytes[0] == 'R' && bytes[1] == 'I', "WAV");
                    Console.WriteLine("PASS synthesized in memory: " + bytes.Length + " bytes");
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
