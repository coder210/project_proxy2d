namespace JoyGame.Config
{
    /// <summary>
    /// 模板玩法常量（components/health_component.h、action_state_component.h、
    /// systems/ai_system.h、spawn_def.h、player_shoot_system.h、bullet_component.h）。
    /// 逻辑坐标单位与模板一致：1 格 = fp One；渲染时 1 格 = PixelsPerCell 像素。
    /// </summary>
    internal static class GameConfig
    {
        public const float FixedTimestep = 1.0f / 20.0f;
        public const int PixelsPerCell = 16;   // 30x20 格 -> 480x320 像素

        // health_component.h
        public const int PlayerMaxHp = 10000;
        // 模板当前值 3000 是“箭判定临时测试”用的；这里恢复设计值 50。
        public const int EnemyMaxHp = 50;
        public const int PlayerRespawnTicks = 60;
        public const int SpawnInvulnTicks = 40;

        // scenes/game_scene.cpp：全清后 1.2s 切结算页；失败留短延迟避免与最后一帧战斗重叠。
        public const float VictoryDelaySeconds = 1.2f;
        public const float DefeatDelaySeconds = 0.6f;

        // spawn_def.h / enemy_maintain_system.h
        public const int MaintainEnemyCount = 10;
        public const int LevelEnemyTotal = 100;
        public const float PatrolRadius = 3.0f;
        public const float DetectRadius = 6.0f;
        public const float AttackRadius = 1.5f;

        // action_state_component.h
        public const int AttackDuration = 18;
        public const int MeleeCooldown = 18;
        public const int BulletCooldown = 12;
        public const int ArrowGoneTicks = 5;
        public const int ShootDrawTicks = 5;

        // melee_attack_system.h
        public const float PlayerMeleeRange = 1.0f;
        public const int PlayerMeleeDamage = 25;
        public const int EnemyMeleeDamage = 20;
        public const float KnockbackSpeed = 6.0f;
        public const int KnockbackTicks = 8;
        public const float KnockbackDecay = 0.8f;

        // player_shoot_system.h / bullet_component.h
        public const float BulletSpeed = 6.0f;
        public const int BulletDamage = 20;
        public const int BulletLifeTicks = 120;
        public const float BulletSpawnOffset = 0.5f;
        public const float BulletHitWid = 0.15625f;
        public const float BulletHitLen = 0.6875f;

        // ai_system.h / pathfinding_system.h
        public const int AiPatrolTimer = 120;
        public const float AiArriveThreshold = 0.2f;
        public const int PfRecomputeInterval = 30;
        public const float PfStep = 2.5f;   // 模板当前临时置 0；这里恢复设计值以便敌人可移动

        // movement_system.h
        public const float MoveSpeedFallback = 2.4f;
        public const float DiagonalFactor = 0.70710678f;

        // 冒烟夹具低血量敌人（仅测试用，不进正常玩法）
        public const float SmokeEnemyNear = 5.625f;
        public const float SmokeEnemyDiag = 3.875f;
        public const int SmokeEnemyHp = 2;

        public const int KillsPerWave = 8;
        public const float HpBarWidth = 120f;
    }
}
