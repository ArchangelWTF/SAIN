using System.Collections.Generic;
using EFT;
using SAIN.Models.Enums;
using SAIN.Models.Structs;
using UnityEngine;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

public class EnemyPartDataClass
{
    private readonly RaycastResult[] _raycastResults =
    [
        new RaycastResult(), // LineofSight
        new RaycastResult(), // Shoot
        new RaycastResult(), // Vision
    ];

    public float TimeSeen { get; private set; }

    public bool CanBeSeen { get; private set; }
    public bool LineOfSight { get; private set; }
    public bool CanShoot { get; private set; }

    public Vector3? ShootPoint
    {
        get { return CanShoot ? _raycastResults[(int)ERaycastCheck.Shoot].GetSuccessPoint() : null; }
    }

    private readonly Dictionary<EBodyPartColliderType, BodyPartCollider> _colliderDictionary = [];

    public EnemyPartDataClass(EBodyPart bodyPart, BifacialTransform transform, List<BodyPartCollider> colliders)
    {
        BodyPart = bodyPart;
        Transform = transform;
        Colliders = colliders;
        _indexMax = colliders.Count - 1;

        foreach (BodyPartCollider collider in colliders)
        {
            if (!_colliderDictionary.ContainsKey(collider.BodyPartColliderType))
            {
                _colliderDictionary.Add(collider.BodyPartColliderType, collider);
            }
        }
    }

    public void Update(float currentTime)
    {
        const float SUCCESS_PERIOD = 0.25f;
        float lineOfSightSuccessTime = _raycastResults[(int)ERaycastCheck.LineofSight].TimeLastSuccess;
        LineOfSight = currentTime - lineOfSightSuccessTime <= SUCCESS_PERIOD;
        float shootSuccessTime = _raycastResults[(int)ERaycastCheck.Shoot].TimeLastSuccess;
        CanShoot = currentTime - shootSuccessTime <= SUCCESS_PERIOD;
        if (!LineOfSight)
        {
            CanBeSeen = false;
            TimeSeen = -1f;
            return;
        }
        float visionSuccessTime = _raycastResults[(int)ERaycastCheck.Vision].TimeLastSuccess;
        CanBeSeen = currentTime - visionSuccessTime <= SUCCESS_PERIOD;
        if (!CanBeSeen)
        {
            TimeSeen = -1f;
            return;
        }
        if (TimeSeen <= 0f)
        {
            TimeSeen = Time.time;
        }
    }

    public void SetLineOfSight(Vector3 castPoint, EBodyPartColliderType colliderType, RaycastHit raycastHit, ERaycastCheck type, float time)
    {
        _raycastResults[(int)type].Update(castPoint, _colliderDictionary[colliderType], raycastHit, time);
    }

    internal void ApplyRaycastHits(Vector3 castPoint, EBodyPartColliderType colliderType, RaycastHit sight, RaycastHit vision, RaycastHit shot, float time)
    {
        // All three rays end at the same point on the same body part in this batch.
        var collider = _colliderDictionary[colliderType];
        Vector3? localPoint = null;
        _raycastResults[(int)ERaycastCheck.LineofSight].Update(castPoint, collider, sight, time, ref localPoint);
        _raycastResults[(int)ERaycastCheck.Vision].Update(castPoint, collider, vision, time, ref localPoint);
        _raycastResults[(int)ERaycastCheck.Shoot].Update(castPoint, collider, shot, time, ref localPoint);
    }

    public SAINBodyPartRaycast GetRaycast() => GetRaycast(null);

    internal SAINBodyPartRaycast GetRaycast(Dictionary<BodyPartCollider, ColliderSample> samples)
    {
        BodyPartCollider collider = GetCollider();
        if (samples == null || !samples.TryGetValue(collider, out var sample))
        {
            sample = new ColliderSample(collider);
            samples?.Add(collider, sample);
        }

        return new SAINBodyPartRaycast
        {
            CastPoint = sample.ClosestPoint(),
            PartType = BodyPart,
            ColliderType = collider.BodyPartColliderType,
        };
    }

    public readonly EBodyPart BodyPart;
    public readonly List<BodyPartCollider> Colliders;
    public readonly BifacialTransform Transform;

    private BodyPartCollider GetCollider()
    {
        BodyPartCollider collider = Colliders[_index];
        _index++;
        if (_index > _indexMax)
        {
            _index = 0;
        }
        return collider;
    }

    private int _index;
    private readonly int _indexMax;

    internal readonly struct ColliderSample
    {
        private readonly Collider collider;
        private readonly Vector3 position;
        private readonly float size;

        internal ColliderSample(BodyPartCollider bodyPart)
        {
            collider = bodyPart.Collider;
            position = bodyPart.transform.position;
            var bounds = collider == null ? default : collider.bounds.size;
            size = bounds.x;
            if (bounds.y < size) size = bounds.y;
            if (bounds.z < size) size = bounds.z;
        }

        internal Vector3 ClosestPoint() =>
            collider.ClosestPoint(position + UnityEngine.Random.insideUnitSphere * size);
    }
}
