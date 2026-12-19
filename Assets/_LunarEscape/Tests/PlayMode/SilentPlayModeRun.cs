using NUnit.Framework;
using UnityEngine;

namespace LunarEscape.Tests
{
    // 仅关闭自动化测试的监听器输出，音源照常播放，仍可验证语音和音效状态。
    [SetUpFixture]
    public sealed class SilentPlayModeRun
    {
        private float originalVolume;

        [OneTimeSetUp]
        public void Mute()
        {
            originalVolume = AudioListener.volume;
            AudioListener.volume = 0f;
            Debug.Log("PlayMode audio muted");
        }

        [OneTimeTearDown]
        public void Restore() => AudioListener.volume = originalVolume;
    }
}
