using System;
using DHUtil.RunTime;
using HarmonyLib;

// ReSharper disable InconsistentNaming

namespace InariDpsMeter
{
    /// <summary>
    /// Every damage in Inari ends up in InGameEntity.ChangeHealth(DamageReceiver):
    ///   RequestDamage -> AcceptHealthChange (resolves Result.Amount, defence, weak points)
    ///                 -> ChangeHealth (checks invincibility, Health = Clamp(Health - Amount, 0, Max))
    /// We read Health before and after, so the recorded value is the damage that was really applied
    /// (0 while invincible, overkill removed), and keep Result.Amount as the "raw" value.
    /// </summary>
    [HarmonyPatch(typeof(InGameEntity), "ChangeHealth", new Type[] { typeof(DamageReceiver) })]
    internal static class ChangeHealthPatch
    {
        [HarmonyPrefix]
        private static void Prefix(InGameEntity __instance, out float __state)
        {
            __state = 0f;
            try { __state = __instance.Health; }
            catch (Exception e) { Log.Error(e); }
        }

        [HarmonyPostfix]
        private static void Postfix(InGameEntity __instance, DamageReceiver damageReceiver, float __state)
        {
            try
            {
                var plugin = DpsMeterPlugin.Instance;
                if (plugin == null) return;
                if (!(__instance is EnemyInGameEntity) && !(__instance is BossInGameEntity)) return;
                if (damageReceiver == null || damageReceiver.Sender == null || damageReceiver.Result == null) return;

                var source = damageReceiver.Sender.Source;
                var attackType = damageReceiver.Sender.AttackType;

                var playerEntity = Singleton<GameManager>.Instance?._playerStateMachine?.Entity;
                bool fromPlayer = source != null && (source is PlayerInGameEntity || source == playerEntity);
                bool unsourced = source == null
                                 && attackType != AttackType.EnemyAttack
                                 && attackType != AttackType.Hazard;
                if (!fromPlayer && !(unsourced && plugin.CountUnsourced)) return;

                float effective = __state - __instance.Health;   // really removed from the HP bar
                float raw = damageReceiver.Result.Amount;         // before clamping / invincibility
                plugin.OnPlayerHit(__instance, attackType, effective, raw, fromPlayer);
            }
            catch (Exception e)
            {
                Log.Error(e);
            }
        }
    }
}
