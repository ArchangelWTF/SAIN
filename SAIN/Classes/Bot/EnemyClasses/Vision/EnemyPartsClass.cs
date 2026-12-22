using System.Collections.Generic;
using SAIN.Components.PlayerComponentSpace;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public class EnemyPartsClass
{
    public EnemyPartsClass(PlayerComponent enemyPlayerComp)
    {
        CreatePartDatas(enemyPlayerComp);
        PartsArray = [.. Parts.Values];
    }

    public bool CanBeSeen { get; private set; }

    public bool LineOfSight { get; private set; }

    public bool CanShoot { get; private set; }

    public Dictionary<EBodyPart, EnemyPartDataClass> Parts { get; } = [];

    public EnemyPartDataClass[] PartsArray { get; private set; }

    private bool _expired;
    private float _expiredAt;

    internal void Invalidate()
    {
        _expired = false;
    }

    internal bool HasCachedMiss(float currentTime) => _expired && currentTime >= _expiredAt;

    public void Update(float currentTime)
    {
        // Once every flag is false, time alone cannot reactivate a part.
        // Re-evaluate on a new ray, an independent part update or a clock rewind.
        if (HasCachedMiss(currentTime))
        {
            return;
        }

        CanBeSeen = false;
        LineOfSight = false;
        CanShoot = false;
        foreach (var part in PartsArray)
        {
            part.Refresh(currentTime);
            if (!CanShoot && part.CanShoot)
            {
                CanShoot = true;
            }

            if (!LineOfSight && part.LineOfSight)
            {
                LineOfSight = true;
            }

            if (!CanBeSeen && part.CanBeSeen)
            {
                CanBeSeen = true;
            }
        }

        _expired = !LineOfSight && !CanShoot;
        _expiredAt = currentTime;
    }

    private void CreatePartDatas(PlayerComponent enemyPlayer)
    {
        var parts = enemyPlayer.BodyParts.Parts;
        foreach (var bodyPart in parts)
        {
            // Zombie skeletons do not have every collider, and a part without one cannot be sampled
            if (bodyPart.Value.Colliders.Count == 0)
            {
                continue;
            }

            Parts.Add(
                bodyPart.Key,
                new EnemyPartDataClass(bodyPart.Key, bodyPart.Value.Transform, bodyPart.Value.Colliders) { Owner = this }
            );
        }
    }
}
