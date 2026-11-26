using UnityEngine;

/// <summary>
/// Todo o som do jogo e sintetizado por codigo na inicializacao: nenhum arquivo
/// de audio entra no projeto. Cada efeito e um vetor de amostras que vira AudioClip.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class SfxKit : MonoBehaviour
{
    public enum Wave { Sine, Square, Saw, Triangle }

    const int Rate = 44100;

    AudioSource source;
    AudioClip[] ticks;
    AudioClip signalClip, shotClip, foulClip, winClip, loseClip;

    public bool Muted { get; private set; }

    void Awake()
    {
        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;

        ticks = new AudioClip[3];
        for (int i = 0; i < 3; i++)
            ticks[i] = Tone("tick" + i, 400f + i * 70f, 0.09f, Wave.Square, 0.22f);

        signalClip = Melody("signal", new[]
        {
            new Note(1320f, 0.00f, 0.26f, Wave.Triangle, 0.34f),
            new Note(1760f, 0.045f, 0.20f, Wave.Triangle, 0.24f)
        });

        shotClip = Gunshot();

        foulClip = Tone("foul", 320f, 0.45f, Wave.Saw, 0.28f, 70f);

        winClip = Melody("win", new[]
        {
            new Note(523f, 0.00f, 0.28f, Wave.Triangle, 0.30f),
            new Note(659f, 0.09f, 0.28f, Wave.Triangle, 0.30f),
            new Note(880f, 0.18f, 0.32f, Wave.Triangle, 0.30f)
        });

        loseClip = Melody("lose", new[]
        {
            new Note(196f, 0.00f, 0.50f, Wave.Saw, 0.26f),
            new Note(147f, 0.15f, 0.55f, Wave.Saw, 0.26f)
        });
    }

    public bool ToggleMute()
    {
        Muted = !Muted;
        return Muted;
    }

    void Play(AudioClip clip)
    {
        if (!Muted && clip != null) source.PlayOneShot(clip);
    }

    public void Tick(int step) { Play(ticks[Mathf.Clamp(step, 0, ticks.Length - 1)]); }
    public void Signal()       { Play(signalClip); }
    public void Shot()         { Play(shotClip); }
    public void Foul()         { Play(foulClip); }
    public void Win()          { Play(winClip); }
    public void Lose()         { Play(loseClip); }

    // ------------------------------------------------------------------
    // Sintese
    // ------------------------------------------------------------------

    struct Note
    {
        public float Freq, Delay, Duration, Gain;
        public Wave Shape;
        public Note(float freq, float delay, float duration, Wave shape, float gain)
        {
            Freq = freq; Delay = delay; Duration = duration; Shape = shape; Gain = gain;
        }
    }

    /// <summary>Ataque curto e queda exponencial que chega a zero exato no fim (sem estalo).</summary>
    static float Envelope(float t, float duration)
    {
        const float attack = 0.006f;
        if (t < attack) return t / attack;
        float k = (t - attack) / Mathf.Max(0.0001f, duration - attack);
        return Mathf.Exp(-5f * k) * Mathf.Max(0f, 1f - k);
    }

    static float Sample(Wave shape, float phase)
    {
        switch (shape)
        {
            case Wave.Square:   return phase < 0.5f ? 1f : -1f;
            case Wave.Saw:      return phase * 2f - 1f;
            case Wave.Triangle: return 4f * Mathf.Abs(phase - 0.5f) - 1f;
            default:            return Mathf.Sin(phase * 2f * Mathf.PI);
        }
    }

    static AudioClip FromSamples(string name, float[] data)
    {
        AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip Tone(string name, float freq, float duration, Wave shape, float gain, float slideTo = 0f)
    {
        return FromSamples(name, ToneSamples(freq, duration, shape, gain, slideTo));
    }

    static float[] ToneSamples(float freq, float duration, Wave shape, float gain, float slideTo)
    {
        int count = Mathf.CeilToInt(Rate * duration);
        float[] data = new float[count];
        float phase = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / Rate;
            float f = slideTo > 0f ? freq * Mathf.Pow(slideTo / freq, t / duration) : freq;
            phase += f / Rate;
            phase -= Mathf.Floor(phase);
            data[i] = Sample(shape, phase) * Envelope(t, duration) * gain;
        }
        return data;
    }

    static AudioClip Melody(string name, Note[] notes)
    {
        float total = 0f;
        foreach (Note n in notes) total = Mathf.Max(total, n.Delay + n.Duration);

        float[] mix = new float[Mathf.CeilToInt(Rate * total)];
        foreach (Note n in notes)
        {
            float[] voice = ToneSamples(n.Freq, n.Duration, n.Shape, n.Gain, 0f);
            int offset = Mathf.RoundToInt(n.Delay * Rate);
            for (int i = 0; i < voice.Length && offset + i < mix.Length; i++)
                mix[offset + i] = Mathf.Clamp(mix[offset + i] + voice[i], -1f, 1f);
        }
        return FromSamples(name, mix);
    }

    /// <summary>Ruido branco passando por um filtro que fecha rapido, mais um baque grave.</summary>
    static AudioClip Gunshot()
    {
        const float duration = 0.34f;
        int count = Mathf.CeilToInt(Rate * duration);
        float[] data = new float[count];
        float lowpass = 0f;
        float phase = 0f;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / Rate;
            float k = t / duration;

            float cutoff = 4200f * Mathf.Pow(180f / 4200f, k);
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / Rate);
            lowpass += a * (Random.Range(-1f, 1f) - lowpass);

            float thumpFreq = 110f * Mathf.Pow(38f / 110f, k);
            phase += thumpFreq / Rate;
            phase -= Mathf.Floor(phase);
            float thump = Mathf.Sin(phase * 2f * Mathf.PI) * Mathf.Exp(-9f * k);

            data[i] = Mathf.Clamp(lowpass * 1.9f * Envelope(t, duration) + thump * 0.5f, -1f, 1f);
        }
        return FromSamples("shot", data);
    }
}
