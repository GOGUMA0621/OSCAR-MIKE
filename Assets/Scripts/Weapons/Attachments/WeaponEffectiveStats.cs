using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 무기 정의 + 장착 부착물 스탯을 합친 읽기 전용 값. 빌드가 바뀔 때만 다시 만든다.
    /// 서버와 오너가 같은 NetworkVariable(빌드)로 계산하므로 결과가 같다.
    /// 피해·연사 간격·사거리는 부착물이 바꾸지 않는다 (정의 값 그대로).
    /// </summary>
    public sealed class WeaponEffectiveStats
    {
        public readonly WeaponDefinition Definition;
        public readonly WeaponBuild Build;
        public readonly float RecoilPitchMultiplier;
        public readonly float RecoilYawMultiplier;
        public readonly float RecoilRecovery;
        public readonly float HipSpreadMultiplier;
        public readonly float AimSpreadMultiplier;
        public readonly float AimTime;
        public readonly float AimMoveSpeedMultiplier;
        public readonly float DrawTime;
        public readonly float ReloadTime;
        public readonly int MagazineSize;
        public readonly float AimFov;
        public readonly float Magnification;

        public WeaponEffectiveStats(WeaponDefinition definition, WeaponBuild build, WeaponAttachmentCatalog catalog)
        {
            Definition = definition;
            Build = build;
            var m = WeaponStatModifiers.Identity;
            int magazine = 0;
            float fov = 0f, magnification = 1f;

            if (definition != null && catalog != null && definition.AttachmentSlots != null)
            {
                foreach (var config in definition.AttachmentSlots)
                {
                    if (config == null) continue;
                    var att = catalog.GetAttachment(build[config.slot]);
                    if (att == null) continue;
                    var a = att.Modifiers;
                    m.recoilPitch *= Mul(a.recoilPitch);
                    m.recoilYaw *= Mul(a.recoilYaw);
                    m.recoilRecovery *= Mul(a.recoilRecovery);
                    m.hipSpread *= Mul(a.hipSpread);
                    m.aimSpread *= Mul(a.aimSpread);
                    m.aimTime *= Mul(a.aimTime);
                    m.aimMoveSpeed *= Mul(a.aimMoveSpeed);
                    m.drawTime *= Mul(a.drawTime);
                    m.reloadTime *= Mul(a.reloadTime);
                    if (a.magazineSize > 0) magazine = a.magazineSize;
                    if (a.aimFov > 0f) fov = a.aimFov;
                    if (a.magnification > magnification) magnification = a.magnification;
                }
            }

            RecoilPitchMultiplier = m.recoilPitch;
            RecoilYawMultiplier = m.recoilYaw;
            if (definition == null)
            {
                RecoilRecovery = 0f; HipSpreadMultiplier = AimSpreadMultiplier = AimMoveSpeedMultiplier = 1f;
                AimTime = 0.15f; DrawTime = ReloadTime = 0f; MagazineSize = 0; AimFov = 60f; Magnification = 1f;
                return;
            }
            RecoilRecovery = definition.RecoilRecovery * m.recoilRecovery;
            HipSpreadMultiplier = m.hipSpread;
            AimSpreadMultiplier = Mathf.Clamp01(definition.AimSpreadMultiplier * m.aimSpread);
            AimTime = Mathf.Max(0.01f, definition.AimTime * m.aimTime);
            AimMoveSpeedMultiplier = Mathf.Clamp(definition.AimMoveSpeedMultiplier * m.aimMoveSpeed, 0.1f, 1f);
            DrawTime = definition.DrawTime * m.drawTime;
            ReloadTime = Mathf.Max(0.1f, definition.ReloadTime * m.reloadTime);
            MagazineSize = Mathf.Clamp(magazine > 0 ? magazine : definition.MagazineSize, 1, short.MaxValue);
            AimFov = fov > 0f ? fov : definition.AimFov;
            Magnification = magnification;
        }

        // 0 은 "설정 안 함"으로 보고 1 로 취급 (에셋을 새로 만들 때 구조체 기본값이 0 이라서)
        private static float Mul(float v) => v > 0f ? v : 1f;

        public float SpreadAt(int shotIndex, float aimBlend) =>
            Definition.SpreadAt(shotIndex) * Mathf.Lerp(HipSpreadMultiplier, 1f, aimBlend);

        public Vector2 RecoilKick(int shotIndex)
        {
            Vector2 k = Definition.RecoilKick(shotIndex);
            return new Vector2(k.x * RecoilPitchMultiplier, k.y * RecoilYawMultiplier);
        }

        public float RecoilRandomYaw => Definition.RecoilRandomYaw * RecoilYawMultiplier;
    }
}
