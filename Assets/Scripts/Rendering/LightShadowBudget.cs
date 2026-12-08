using System.Collections.Generic;
using UnityEngine;

namespace OskarMike.Rendering
{
    /// <summary>
    /// 실시간 라이트 비용 조절기 (클라이언트 로컬, 씬당 1개).
    /// Forward+에서는 라이트 개수 자체보다 그림자가 비싸므로,
    /// 현재 렌더링 카메라에 가장 가까운 <see cref="maxShadowedLights"/>개의 <see cref="BudgetedLight"/>만 그림자를 켜고
    /// <see cref="cullDistance"/>보다 먼 라이트는 꺼 둔다. 등기구 메시(발광 재질)는 그대로 보이므로 먼 곳도 밝아 보인다.
    /// 성능 노브: maxShadowedLights, cullDistance, (URP 에셋의) 추가 라이트 그림자 해상도.
    ///
    /// 깜빡임 방지:
    /// - 히스테리시스: 이미 그림자를 가진 라이트는 <see cref="hysteresis"/>(m)만큼 더 가까운 것으로 취급한다.
    ///   두 등기구 사이 경계에서 몇 cm 움직일 때마다 그림자 대상이 바뀌던 문제를 막는다.
    /// - 페이드: 그림자를 얻거나 잃을 때 shadowStrength 를 <see cref="fadeTime"/>초 동안 0↔원래 값으로 바꾼다.
    ///   그림자 없는 라이트는 벽·물체를 통과해 비추므로, 갑자기 바뀌면 그 아래가 번쩍인다.
    /// </summary>
    public sealed class LightShadowBudget : MonoBehaviour
    {
        [Min(0)] [SerializeField] private int maxShadowedLights = 6;
        [Min(1f)] [SerializeField] private float cullDistance = 45f;
        [Min(0.02f)] [SerializeField] private float updateInterval = 0.25f;
        [Tooltip("이미 그림자를 가진 라이트를 이만큼(m) 더 가깝게 취급한다. 경계에서 그림자 대상이 반복해서 바뀌는 것을 막는다.")]
        [Min(0f)] [SerializeField] private float hysteresis = 3f;
        [Tooltip("그림자를 얻거나 잃을 때 세기를 바꾸는 시간(초). 0이면 즉시 바뀐다.")]
        [Min(0f)] [SerializeField] private float fadeTime = 0.4f;

        private readonly List<(float score, BudgetedLight light)> sorted = new List<(float, BudgetedLight)>();
        private readonly HashSet<BudgetedLight> wanted = new HashSet<BudgetedLight>();
        // 그림자 페이드 상태 (0 = 그림자 없음, 1 = 원래 세기). 여기 있는 라이트는 그림자가 켜져 있다.
        private readonly Dictionary<BudgetedLight, float> fade = new Dictionary<BudgetedLight, float>();
        private readonly Dictionary<BudgetedLight, float> baseStrength = new Dictionary<BudgetedLight, float>();
        private readonly List<BudgetedLight> scratch = new List<BudgetedLight>();
        private float nextUpdate;

        public int MaxShadowedLights { get => maxShadowedLights; set => maxShadowedLights = Mathf.Max(0, value); }
        public float CullDistance { get => cullDistance; set => cullDistance = Mathf.Max(1f, value); }

        private void OnEnable()
        {
            nextUpdate = 0f;
        }

        private void OnDisable()
        {
            // 세기를 원래대로 돌려 둔다 (BudgetedLight.OnDisable 이 켜짐/그림자 종류를 복구한다).
            foreach (var kv in baseStrength)
                if (kv.Key != null && kv.Key.Light != null) kv.Key.Light.shadowStrength = kv.Value;
            fade.Clear();
            wanted.Clear();
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextUpdate)
            {
                nextUpdate = Time.unscaledTime + updateInterval;
                Camera cam = FindViewCamera();
                if (cam != null) Apply(cam.transform.position);
            }
            UpdateFades(fadeTime > 0f ? Time.unscaledDeltaTime / fadeTime : 1f);
        }

        private void Apply(Vector3 viewPos)
        {
            IReadOnlyList<BudgetedLight> lights = BudgetedLight.Active;

            sorted.Clear();
            for (int i = 0; i < lights.Count; i++)
            {
                BudgetedLight bl = lights[i];
                if (bl == null || bl.Light == null) continue;
                if (!baseStrength.ContainsKey(bl)) baseStrength[bl] = bl.Light.shadowStrength;

                // 라이트가 닿는 거리만큼 여유를 둬서, 컬링 경계에서 바닥의 빛이 갑자기 꺼지지 않게 한다.
                float reach = cullDistance + bl.Light.range;
                float dist = Vector3.Distance(bl.transform.position, viewPos);
                bool inRange = dist <= reach;
                if (bl.Light.enabled != inRange) bl.Light.enabled = inRange;
                if (!inRange)
                {
                    StopShadow(bl); // 꺼진 라이트는 페이드할 필요가 없다
                    continue;
                }
                // 예산이 관리하지 않는 그림자(씬에 저장된 초기 상태 등)는 끈다. 선택되면 아래에서 페이드 인한다.
                if (!fade.ContainsKey(bl) && bl.Light.shadows != LightShadows.None) bl.Light.shadows = LightShadows.None;
                if (bl.ShadowType == LightShadows.None || dist > cullDistance) continue;

                float score = wanted.Contains(bl) ? dist - hysteresis : dist;
                sorted.Add((score, bl));
            }

            sorted.Sort((a, b) => a.score.CompareTo(b.score));
            wanted.Clear();
            for (int i = 0; i < sorted.Count && i < maxShadowedLights; i++)
            {
                BudgetedLight bl = sorted[i].light;
                wanted.Add(bl);
                if (!fade.ContainsKey(bl))
                {
                    fade[bl] = fadeTime > 0f ? 0f : 1f;
                    bl.Light.shadows = bl.ShadowType;
                    bl.Light.shadowStrength = baseStrength[bl] * fade[bl];
                }
            }
        }

        private void UpdateFades(float step)
        {
            if (fade.Count == 0) return;
            scratch.Clear();
            scratch.AddRange(fade.Keys);
            foreach (BudgetedLight bl in scratch)
            {
                if (bl == null || bl.Light == null)
                {
                    fade.Remove(bl);
                    continue;
                }
                float f = fade[bl];
                float target = wanted.Contains(bl) ? 1f : 0f;
                if (Mathf.Approximately(f, target))
                {
                    if (target == 0f) StopShadow(bl);
                    continue;
                }
                f = Mathf.MoveTowards(f, target, step);
                fade[bl] = f;
                bl.Light.shadowStrength = baseStrength[bl] * f;
                if (f <= 0f) StopShadow(bl);
            }
        }

        private void StopShadow(BudgetedLight bl)
        {
            fade.Remove(bl);
            wanted.Remove(bl);
            if (bl.Light.shadows != LightShadows.None) bl.Light.shadows = LightShadows.None;
            if (baseStrength.TryGetValue(bl, out float s)) bl.Light.shadowStrength = s;
        }

        private static Camera FindViewCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.isActiveAndEnabled) return main;

            Camera best = null;
            foreach (Camera c in Camera.allCameras)
            {
                if (c.targetTexture != null) continue; // 아이콘 렌더 카메라 등 제외
                if (best == null || c.depth > best.depth) best = c;
            }
            return best;
        }
    }
}
