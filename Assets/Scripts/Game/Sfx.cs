using DH.Sim;
using UnityEngine;

namespace DH.Game
{
    /// <summary>Placeholder sounds, generated at start-up.</summary>
    sealed class Sfx
    {
        const int Rate = 44100;
        readonly AudioSource source;
        readonly AudioClip bounce, rim, board, fence, net, slap, thud;

        public Sfx(GameObject host)
        {
            source = host.AddComponent<AudioSource>();
            source.spatialBlend = 0;
            bounce = Clip("Bounce", 0.14f, 105, 0.5f, 0.2f, 0.06f);
            rim = Clip("Rim", 0.4f, 540, 0.96f, 0.1f, 0.4f, 811);
            board = Clip("Board", 0.18f, 170, 0.6f, 0.3f, 0.12f);
            fence = Clip("Fence", 0.45f, 0, 1, 0.7f, 0.7f);
            net = Clip("Net", 0.3f, 0, 1, 0.6f, 0.95f);
            slap = Clip("Slap", 0.1f, 230, 0.5f, 0.6f, 0.3f);
            thud = Clip("Thud", 0.4f, 80, 0.5f, 0.25f, 0.04f);
        }

        public void On(SimEvent e)
        {
            switch (e.Type)
            {
                case Ev.Bounce: Play(bounce, 0.1f + e.Power * 0.1f); break;
                case Ev.Rim: Play(rim, 0.1f + e.Power * 0.1f); break;
                case Ev.Board: Play(board, 0.2f + e.Power * 0.06f); break;
                case Ev.Fence: Play(fence, 0.3f); break;
                case Ev.Net: Play(net, 0.6f); break;
                case Ev.Block: case Ev.Steal: case Ev.Foul: Play(slap, 0.6f); break;
                case Ev.Dunk: case Ev.Knockdown: case Ev.Buzzer: Play(thud, 0.9f); break;
            }
        }

        void Play(AudioClip c, float volume)
        {
            source.pitch = Random.Range(0.94f, 1.06f);
            source.PlayOneShot(c, Mathf.Clamp01(volume));
        }

        /// <summary>A sliding tone plus filtered noise. Bright runs from a dull thump (0) to a hiss (1).</summary>
        static AudioClip Clip(string name, float length, float hz, float slide, float noise, float bright, float second = 0)
        {
            int n = (int)(length * Rate);
            float[] d = new float[n];
            System.Random r = new System.Random(n);
            float a = 0, b = 0, low = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n, fall = Mathf.Exp(-t * 6.5f), f = Mathf.Pow(slide, t);
                a += hz * f / Rate; b += second * f / Rate;
                low += ((float)r.NextDouble() * 2 - 1 - low) * Mathf.Clamp(bright, 0.02f, 1);
                float tone = hz > 0 ? Mathf.Sin(a * Mathf.PI * 2) + (second > 0 ? 0.6f * Mathf.Sin(b * Mathf.PI * 2) : 0) : 0;
                d[i] = Mathf.Clamp((tone * 0.6f + low * noise) * fall, -1, 1);
            }
            AudioClip c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }
    }
}
