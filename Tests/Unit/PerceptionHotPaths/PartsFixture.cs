using SAIN.Models.Enums;
using SAIN.SAINComponent.Classes.EnemyClasses;
using UnityEngine;

namespace SAIN.Components.PlayerComponentSpace;

public sealed class PlayerComponent
{
    public PlayerComponent BodyParts => this;
    public Dictionary<EBodyPart, (BifacialTransform Transform, List<BodyPartCollider> Colliders)> Parts { get; } =
        Enumerable.Range(0, 7).ToDictionary(i => (EBodyPart)i, _ => (new BifacialTransform(), new List<BodyPartCollider> { new() }));
}

internal static class PartsFixture
{
    internal static void Verify()
    {
        var player = new PlayerComponent();
        var group = new EnemyPartsClass(player);
        var reference = new EnemyPartsClass(player);
        var random = new System.Random(348);
        var wall = new Collider();
        for (int i = 0; i < 25000; i++)
        {
            float now = Time.time = (i % 800) * .03125f;
            int k = random.Next(7);
            RaycastHit Hit() => new(random.Next(2) == 1 ? wall : null);
            var (a, v, s) = (Hit(), Hit(), Hit());
            var type = (ERaycastCheck)random.Next(3);
            foreach (var set in new[] { group, reference })
            {
                var part = set.PartsArray[k];
                if (i % 29 == 0) part.ApplyRaycastHits(default, default, a, v, s, now);
                if (i % 37 == 0) part.SetLineOfSight(default, default, a, type, now);
                if (i % 43 == 0) part.Update(0f);
            }
            group.Update(now);
            var parts = reference.PartsArray;
            foreach (var part in parts) part.Update(now);
            if ((group.LineOfSight, group.CanBeSeen, group.CanShoot) !=
                (parts.Any(p => p.LineOfSight), parts.Any(p => p.CanBeSeen), parts.Any(p => p.CanShoot)))
                throw new Exception($"Aggregate visibility diverged at {i}");
            for (int j = 0; j < parts.Length; j++)
            {
                var x = group.PartsArray[j];
                var y = parts[j];
                if ((x.LineOfSight, x.CanBeSeen, x.CanShoot, x.ShootPoint, x.TimeSeen) !=
                    (y.LineOfSight, y.CanBeSeen, y.CanShoot, y.ShootPoint, y.TimeSeen))
                    throw new Exception($"Part {j} diverged at {i}");
            }
        }
        Console.WriteLine("Passed 25,000 visibility frames with independent and batched rays, expiry and clock resets.");
    }
}
