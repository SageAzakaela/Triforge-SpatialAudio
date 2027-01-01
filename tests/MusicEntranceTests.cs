using System.Reflection;
using TriForgeSpatial;
using Triforge.Api;

// Exercise the real insert processor with synthetic diagnostic samples. Reflection
// only supplies the API-owned block; no game, audio device or soundtrack is needed.
static class MusicEntranceTests
{
    const int Rate = 48000;
    static readonly MethodInfo SetBlock = typeof(SoundBusBlock).GetMethod("Set", BindingFlags.Instance | BindingFlags.NonPublic)!;
    static readonly MethodInfo ProcessMusic = typeof(PublicAudio).GetMethod("Music", BindingFlags.Instance | BindingFlags.NonPublic)!;
    static void ChangePlace(PublicAudio audio) => audio.ResetPlace();

    sealed class Feed
    {
        public readonly PublicAudio Audio = new(null!);
        readonly SoundBusBlock block = (SoundBusBlock)Activator.CreateInstance(typeof(SoundBusBlock), true)!;
        long at;
        public Feed(JuiceSettings settings)
        {
            Audio.Current = AudioFrame.Initial with
            {
                Juice = settings, MusicOn = true, Playing = true,
                Track = 2, TrackSerial = 1
            };
        }
        public float[] Render(int frames)
        {
            var input = new float[frames * 2];
            var output = new float[input.Length];
            for (int i = 0; i < frames; i++, at++)
            {
                input[2 * i] = .1f * MathF.Sin(2 * MathF.PI * 220 * at / Rate);
                input[2 * i + 1] = .08f * MathF.Sin(2 * MathF.PI * 330 * at / Rate);
            }
            SetBlock.Invoke(block, [null, input, output, frames, Rate]);
            ProcessMusic.Invoke(Audio, [block]);
            for (int i = 0; i < output.Length; i++) output[i] += input[i];
            return output;
        }
        public void SetTrack(int track) => Audio.Current = Audio.Current with
        {
            Track = track, TrackSerial = Audio.Current.TrackSerial + 1
        };
    }

    static float Peak(float[] samples) => samples.Max(Math.Abs);
    static bool Same(float[] left, float[] right) => left.SequenceEqual(right);

    public static void Run(Action<bool, string> check)
    {
        var plain = new JuiceSettings(MusicEq: false, AutoTempo: false, MusicLevel: 1, Duck: 0, ImpactDuck: 0);
        var control = new Feed(plain);
        var moved = new Feed(plain);
        control.Render(Rate); moved.Render(Rate);
        ChangePlace(moved.Audio);
        check(Same(control.Render(512), moved.Render(512)), "same song has no new fade after an area change");
        for (int i = 0; i < 5; i++) ChangePlace(moved.Audio);
        check(Same(control.Render(512), moved.Render(512)), "repeated room changes preserve the continuing song");

        control = new Feed(plain); moved = new Feed(plain);
        control.Render(Rate / 4); moved.Render(Rate / 4);
        ChangePlace(moved.Audio);
        check(Same(control.Render(512), moved.Render(512)), "room change during an entrance preserves fade progress");

        control = new Feed(plain); moved = new Feed(plain);
        control.Render(Rate); moved.Render(Rate);
        control.SetTrack(18); moved.SetTrack(18);
        ChangePlace(moved.Audio);
        var entrance = moved.Render(512);
        check(Peak(entrance) < .001f && Same(control.Render(512), entrance), "actual track change still starts one entrance at a room boundary");
        control.Render(Rate / 4); moved.Render(Rate / 4);
        ChangePlace(moved.Audio);
        check(Same(control.Render(512), moved.Render(512)), "later room change does not restart the new track entrance");
        moved.Render(Rate);
        check(Peak(moved.Render(512)) > .09f, "new track reaches full level");

        // File replacements use a new serial even when the native track slot is unchanged.
        moved.Audio.Current = moved.Audio.Current with { TrackSerial = moved.Audio.Current.TrackSerial + 1, FileMusic = true };
        check(Peak(moved.Render(512)) < .001f, "music-pack file change on the same track slot still fades");

        moved = new Feed(plain with { Fades = false });
        ChangePlace(moved.Audio); moved.SetTrack(18);
        check(Peak(moved.Render(512)) > .09f, "disabled entrances remain immediate through room and track changes");
        moved = new Feed(plain); moved.SetTrack(15);
        check(Peak(moved.Render(512)) > .09f, "short fanfares remain immediate");

        moved = new Feed(plain); moved.Render(Rate); moved.Audio.Reset();
        check(Peak(moved.Render(512)) < .001f, "full game reset still resets the music processor");

        // Also preserve filter, stereo, cue/impact duck and active voice state.
        var polished = new JuiceSettings(DialogueActive: true);
        control = new Feed(polished); moved = new Feed(polished);
        control.Audio.Current = control.Audio.Current with { FileMusic = true, CueSerial = 3, ImpactSerial = 4 };
        moved.Audio.Current = control.Audio.Current;
        control.Render(Rate); moved.Render(Rate);
        ChangePlace(moved.Audio);
        check(Same(control.Render(512), moved.Render(512)), "room changes preserve EQ, stereo, tempo and ducking continuity");

        var clip = new PcmClip(Enumerable.Repeat(.1f, 2048).ToArray(), Rate, "diagnostic");
        moved.Audio.Foley.Enqueue(clip, 0, 0, 1, true);
        ChangePlace(moved.Audio);
        var foley = new float[1024];
        moved.Audio.Foley.Render(foley, Rate, moved.Audio.Current with { EffectsOn = true, Mix = new MixSettings(Enabled: true) });
        check(foley.All(v => v == 0), "place reset still discards old-room footsteps");
    }
}
