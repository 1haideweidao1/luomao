using System;
using System.Collections.Generic;

namespace 海战棋肉鸽
{
    // ===== 分队 =====

    public static class SquadPool
    {
        public static void Apply(RunState run, int idx)
        {
            run.Fleet.Clear();
            run.Skills.Clear();
            run.Relics.Clear();

            if (idx == 0)
            {
                run.Gold = 100; run.HP = 5; run.MaxHP = 5; run.DeployLimit = 5;
                run.Fleet.Add(4); run.Fleet.Add(3);
                run.Skills.Add(SkillType.Scout);
                run.Relics.Add(RelicType.Flare);
            }
            else if (idx == 1)
            {
                run.Gold = 300; run.HP = 5; run.MaxHP = 5; run.DeployLimit = 5;
                run.Fleet.Add(4); run.Fleet.Add(3);
                run.Relics.Add(RelicType.LogBook);
                run.Relics.Add(RelicType.NavyFlag);
            }
            else if (idx == 2)
            {
                run.Gold = 100; run.HP = 4; run.MaxHP = 4; run.DeployLimit = 6;
                run.Fleet.Add(3); run.Fleet.Add(2); run.Fleet.Add(2);
                run.Relics.Add(RelicType.FastReload);
            }
            else if (idx == 3)
            {
                run.Gold = 100; run.HP = 7; run.MaxHP = 7; run.DeployLimit = 5;
                run.Fleet.Add(4); run.Fleet.Add(3);
                run.Relics.Add(RelicType.Radar);
                run.Relics.Add(RelicType.CaptainMedal);
            }
            else if (idx == 4)
            {
                run.Gold = 50; run.HP = 5; run.MaxHP = 5; run.DeployLimit = 5;
                run.Fleet.Add(5); run.Fleet.Add(2);
                run.Skills.Add(SkillType.Radar);
                run.Relics.Add(RelicType.Trident);
            }
            else
            {
                run.Gold = 150; run.HP = 5; run.MaxHP = 5; run.DeployLimit = 5;
                run.Fleet.Add(4); run.Fleet.Add(3);
                for (int i = 0; i < 3; i++)
                {
                    RelicType r = RelicPool.RandomCommon();
                    int t = 0;
                    while (!RelicPool.CanAdd(run, r) && t < 10) { r = RelicPool.RandomCommon(); t++; }
                    if (RelicPool.CanAdd(run, r)) run.Relics.Add(r);
                }
            }
        }

    }
}
