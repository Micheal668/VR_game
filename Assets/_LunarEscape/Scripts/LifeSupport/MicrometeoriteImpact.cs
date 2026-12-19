using UnityEngine;

namespace LunarEscape
{
    // 事故日才启用窗户缓漏和舱外碎块。压力取自生命保障系统，不另设耗氧计时器。
    public sealed class MicrometeoriteImpact : MonoBehaviour
    {
        [SerializeField] private LifeSupportMission life;
        [SerializeField] private ParticleSystem air, smoke;
        [SerializeField] private Transform fragment;
        [SerializeField] private Light glow;
        private AudioSource hiss, crackle;
        public bool Venting { get; private set; }

        public void Configure(LifeSupportMission support, ParticleSystem leak,
            ParticleSystem plume, Transform rock, Light ember)
        {
            life = support; air = leak; smoke = plume; fragment = rock; glow = ember;
        }

        private void Awake()
        {
            hiss = FeedbackSounds.CreateLoop(air.transform, "Escaping air", FeedbackSound.WindowLeakLoop, 1);
            crackle = FeedbackSounds.CreateLoop(fragment, "Cooling rock", FeedbackSound.CoolingRockLoop, 1);
            hiss.maxDistance = 6;
            crackle.maxDistance = 4;
        }

        private void OnEnable()
        {
            hiss.Play();
            crackle.Play();
        }

        private void OnDisable()
        {
            if (hiss != null) hiss.Stop();
            if (crackle != null) crackle.Stop();
            Venting = false;
        }

        private void Update()
        {
            bool pressure = life.WindowLeakRate > 0 && life.BaseOxygen > 0 && !life.Station.IsTerminal;
            if (Venting != pressure)
            {
                Venting = pressure;
                if (pressure) air.Play();
                else
                {
                    air.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
            // 舱外余热和扬尘不随气闸开闭而消失。
            if (life.IsGroundActive && !smoke.isEmitting) smoke.Play();
            if (life.Station.IsTerminal && smoke.isEmitting) smoke.Stop(true,ParticleSystemStopBehavior.StopEmitting);
            float strength = pressure ? Mathf.Clamp01(life.BaseOxygen / 25) : 0;
            hiss.volume = Mathf.MoveTowards(hiss.volume, strength * .26f, Time.deltaTime);
            crackle.volume = Mathf.MoveTowards(crackle.volume, life.IsGroundActive ? .3f : 0f, Time.deltaTime);
            glow.intensity = 2.1f + 1.4f * Mathf.PerlinNoise(Time.time * 2.4f, 4.7f);
        }
    }
}
