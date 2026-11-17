using Abyss.Core;
using Abyss.Orbit;
using System.Numerics;
[assembly: AbyssPlugin<SoundCheck>]
namespace Abyss.Orbit;

public sealed class SoundCheck : IPlugin
{
    public void Build(Schedule schedule) =>
        schedule.AddFlow("Sound check", static async flow =>
        {
            AudioClipId music = flow.Assets.LoadAudioClip(Addresses.Audio.Music);
            AudioClipId hit = flow.Assets.LoadAudioClip(Addresses.Audio.Hit);
            await flow.Loaded(music);
            await flow.Loaded(hit);

            Sound theme = flow.World.Audio.Play(music, new PlayOptions { Loop = true, Volume = 0.5f, FadeIn = 2f });

            var random = new Random();
            for (int i = 0; i < 10; i++)
            {
                await flow.Seconds(1f);
                var at = new Vector3((random.NextSingle() * 20f) - 10f, 0f, (random.NextSingle() * 20f) - 10f);
                flow.World.Audio.PlayAt(hit, at, new PlayOptions { Pitch = 0.9f + (random.NextSingle() * 0.2f), MaxDistance = 30f });
            }

            flow.World.Audio.Stop(theme, fadeOut: 3f);
        });
}