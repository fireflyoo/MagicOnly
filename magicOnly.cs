using System;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using TerrariaApi.Server;
using TShockAPI;

namespace MagicOnlyPlugin
{
    [ApiVersion(2, 1)]
    public class MagicOnlyPlugin : TerrariaPlugin
    {
        public override string Name => "MagicOnly";
        public override string Author => "Assistant";
        public override string Description => "Only magic weapons deal damage to enemies; repeated violations trigger warnings and Cursed debuff.";
        public override Version Version => new Version(1, 4, 0, 0);

        // 记录每位玩家连续使用非魔法武器攻击的次数
        private readonly int[] _violationCounts = new int[Main.maxPlayers];

        // 每次触发诅咒的持续时间（单位：帧，60 帧 = 1 秒，这里设为 5 秒）
        private const int CursedDurationTicks = 300;

        public MagicOnlyPlugin(Main game) : base(game) { }

        public override void Initialize()
        {
            ServerApi.Hooks.NpcStrike.Register(this, OnNpcStrike);
            ServerApi.Hooks.ServerLeave.Register(this, OnServerLeave);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ServerApi.Hooks.NpcStrike.Deregister(this, OnNpcStrike);
                ServerApi.Hooks.ServerLeave.Deregister(this, OnServerLeave);
            }
            base.Dispose(disposing);
        }

        private void OnServerLeave(LeaveEventArgs args)
        {
            if (args.Who >= 0 && args.Who < _violationCounts.Length)
            {
                _violationCounts[args.Who] = 0;
            }
        }

        private void OnNpcStrike(NpcStrikeEventArgs args)
        {
            if (args.Handled)
                return;

            Player player = args.Player;
            if (player == null || !player.active || player.whoAmI < 0 || player.whoAmI >= Main.maxPlayers)
                return;

            NPC npc = args.Npc;
            if (npc == null || !npc.active || npc.whoAmI < 0 || npc.whoAmI >= Main.maxNPCs)
                return;

            Item heldItem = player.HeldItem;

            // 判断当前手持物品是否为魔法武器
            bool isMagicWeapon = heldItem != null
                                 && heldItem.type > ItemID.None
                                 && heldItem.magic;

            if (isMagicWeapon)
            {
                // 改用魔法武器攻击后重置违规计数
                _violationCounts[player.whoAmI] = 0;
                return;
            }

            // 1. 服务端伤害与击退归零，拦截后续扣血
            args.Damage = 0;
            args.KnockBack = 0f;
            args.Handled = true;

            // 2. 立即同步 NPC 真实血量给客户端，防止客户端本地预测导致假掉血
            NetMessage.SendData((int)PacketTypes.NpcUpdate, -1, -1, NetworkText.Empty, npc.whoAmI);

            // 3. 累计非魔法武器攻击次数
            _violationCounts[player.whoAmI]++;
            int count = _violationCounts[player.whoAmI];

            TSPlayer tsPlayer = TShock.Players[player.whoAmI];
            if (tsPlayer == null || !tsPlayer.Active)
                return;

            // 超过 5 次发送警告提示
            if (count > 5)
            {
                tsPlayer.SendWarningMessage($"[魔法限制] 本服仅允许使用魔法武器！你已违规攻击 {count} 次，超过 10 次将被施加诅咒！");
            }

            // 超过 10 次施加 Cursed（诅咒）减益
            if (count > 10)
            {
                tsPlayer.SetBuff(BuffID.Cursed, CursedDurationTicks);
            }
        }
    }
}
