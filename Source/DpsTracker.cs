using System.Collections.Generic;
using UnityEngine;

namespace InariDpsMeter
{
    public enum DpsResetMode
    {
        ManualResets,
        ResetOnEnemyChange,
        LockToFirstEnemy,
    }

    internal struct HitRecord
    {
        public float Time;
        public float Effective;   // damage actually applied to the HP bar
        public float Raw;         // Result.Amount (includes overkill)
        public string Type;
        public InGameEntity Target;
    }

    internal sealed class DpsTracker
    {
        public readonly List<HitRecord> Hits = new List<HitRecord>();

        public bool Running = true;
        /// <summary>Seconds the meter was running since the first recorded hit (frozen while paused).</summary>
        public float ActiveTime;
        public InGameEntity LastTarget;
        public float LastHitTime;
        public float MaxHit;

        private InGameEntity _locked;

        public void Reset()
        {
            Hits.Clear();
            ActiveTime = 0f;
            MaxHit = 0f;
            LastTarget = null;
            LastHitTime = 0f;
            _locked = null;
        }

        public void TogglePause() { Running = !Running; }

        public void Update(float dt, float idleResetSeconds)
        {
            if (Hits.Count == 0) return;
            if (Running) ActiveTime += dt;
            if (idleResetSeconds > 0f && Time.time - LastHitTime > idleResetSeconds)
                Reset();
        }

        /// <summary>Applies the reset mode. Returns false when the hit must be ignored.</summary>
        private bool Accept(InGameEntity target, DpsResetMode mode)
        {
            switch (mode)
            {
                case DpsResetMode.ResetOnEnemyChange:
                    if (Hits.Count > 0 && LastTarget != target) Reset();
                    return true;

                case DpsResetMode.LockToFirstEnemy:
                    // Unity-null aware: destroyed objects compare equal to null
                    if (_locked == null || _locked.IsDead || !_locked.gameObject.activeInHierarchy)
                    {
                        if (_locked != null || Hits.Count > 0) Reset();   // previous fight is over
                        _locked = target;
                        return true;
                    }
                    return _locked == target;

                default:
                    return true;
            }
        }

        public bool OnHit(InGameEntity target, string type, float effective, float raw, bool countOverkill, DpsResetMode mode)
        {
            if (!Running) return false;
            float value = countOverkill ? raw : effective;
            if (value <= 0f) return false;
            if (!Accept(target, mode)) return false;

            var now = Time.time;
            Hits.Add(new HitRecord { Time = now, Effective = value, Raw = raw, Type = type, Target = target });
            LastTarget = target;
            LastHitTime = now;
            if (value > MaxHit) MaxHit = value;
            return true;
        }
    }
}
