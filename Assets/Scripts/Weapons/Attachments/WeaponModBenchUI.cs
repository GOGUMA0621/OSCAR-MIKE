using System.Collections.Generic;
using OskarMike.Network.Player;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace OskarMike.Weapons
{
    /// <summary>
    /// 정비대 화면 (오너 전용, IMGUI 전체 화면). <see cref="WeaponModBench"/> 가 로컬 플레이어에 붙이고 연다.
    ///
    /// 가운데 큰 무기 미리보기(옆모습), 그 위아래로 슬롯 상자. 상자는 그 부착물이 달린 위치(x 순서)에 맞춰 놓이고
    /// 마우스를 올리거나 고르면 무기 위 장착 지점까지 지시선을 그린다. 상자를 누르면 후보 목록이 펼쳐지고,
    /// 후보에 마우스를 올리면 미리보기와 왼쪽 아래 스탯 막대가 바뀔 결과를 보여 준다 (초록 = 좋아짐, 빨강 = 나빠짐).
    /// 우클릭 = 해제, 드래그 = 회전, 더블클릭 = 시점 초기화, Esc = 닫기 (게임 입력은 열려 있는 동안 꺼짐).
    /// 장착 요청은 <see cref="PlayerWeaponMods"/> 로 보낸다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponModBenchUI : MonoBehaviour
    {
        // 1920×1080 기준 레이아웃
        private const float RefW = 1920f, RefH = 1080f;
        private const float BoxW = 300f, BoxH = 66f, ItemH = 46f;
        private static readonly Rect PreviewArea = new Rect(200f, 300f, 1520f, 475f);
        private const float TopRowY = 205f, BottomRowY = 810f;
        private static readonly Color Background = new Color(0.035f, 0.04f, 0.047f, 1f);
        private static readonly Color Accent = new Color(0.45f, 0.72f, 0.95f);
        private static readonly Color Orange = new Color(1f, 0.62f, 0.2f);

        private PlayerNetworkController controller;
        private PlayerHealth health;
        private PlayerWeaponLoadout loadout;
        private PlayerWeaponMods mods;
        private WeaponModBench bench;
        private bool open;
        private int enableInputFrame = -1;
        private WeaponSlot tab = WeaponSlot.Primary;
        private WeaponPreviewStudio preview;
        private bool dragging;
        private float lastClickTime;

        private WeaponAttachmentSlot? openSlot;     // 후보 목록이 펼쳐진 슬롯

        // 마우스를 올린 대상 (Layout 에서 초기화 → 그리면서 채움 → 다음 Update 에서 반영)
        private bool hoverValid, nextHoverValid;
        private WeaponBuild hoverBuild, nextHoverBuild;
        private WeaponDefinition hoverWeapon, nextHoverWeapon;
        private WeaponAttachmentDefinition hoverAttachment, nextHoverAttachment;
        private WeaponAttachmentSlot? hoverSlot, nextHoverSlot;

        private GUIStyle title, tabStyle, tabOn, slotName, partName, partEmpty, item, itemOn, itemOff, statName, statValue, hint, descTitle, descText, center;
        private Texture2D white, circle;
        private Font font;
        private readonly List<SlotLayout> layout = new List<SlotLayout>();
        private readonly List<ushort> candidateBuffer = new List<ushort>();

        private struct SlotLayout
        {
            public WeaponAttachmentSlotConfig Config;
            public Vector2 Anchor;     // 화면 좌표 (기준 해상도)
            public bool HasAnchor;
            public bool Top;
            public Rect Box;
        }

        public bool IsOpen => open;

        private void Awake()
        {
            controller = GetComponent<PlayerNetworkController>();
            health = GetComponent<PlayerHealth>();
            loadout = GetComponent<PlayerWeaponLoadout>();
            mods = GetComponent<PlayerWeaponMods>();
        }

        public void Open(WeaponModBench from)
        {
            if (open || controller == null || mods == null || mods.Catalog == null) return;
            bench = from;
            if (from != null && from.Font != font) { font = from.Font; title = null; }
            open = true;
            openSlot = null;
            tab = loadout != null && loadout.ActiveSlot == WeaponSlot.Secondary ? WeaponSlot.Secondary : WeaponSlot.Primary;
            controller.DisableGameplayInput();
            preview ??= new WeaponPreviewStudio(1600, 500, Background);
            preview.Yaw = WeaponPreviewStudio.DefaultYaw;
            preview.Pitch = WeaponPreviewStudio.DefaultPitch;
        }

        public void Close() => Close(false);

        /// <param name="deferInput">Esc 로 닫을 때: 같은 프레임에 설정 메뉴(Esc)가 열리지 않도록 입력 복구를 한 프레임 미룬다.</param>
        private void Close(bool deferInput)
        {
            if (!open) return;
            open = false;
            bench = null;
            openSlot = null;
            if (deferInput) enableInputFrame = Time.frameCount + 1;
            else if (health == null || !health.Dead) controller.EnableGameplayInput();
            preview?.Dispose();
            preview = null;
        }

        private void Update()
        {
            if (enableInputFrame >= 0 && Time.frameCount >= enableInputFrame)
            {
                enableInputFrame = -1;
                if (controller != null && controller.IsSpawned && (health == null || !health.Dead)) controller.EnableGameplayInput();
            }
            if (!open) return;
            if (controller == null || !controller.IsSpawned || !controller.IsOwner) { Close(); return; }
            if (health != null && health.Dead) { Close(); return; }
            if (bench == null || (bench.transform.position - transform.position).sqrMagnitude > mods.BenchRange * mods.BenchRange) { Close(); return; }
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (openSlot.HasValue) openSlot = null;   // 목록이 열려 있으면 목록만 닫기
                else { Close(true); return; }
            }
#endif
            hoverValid = nextHoverValid;
            hoverBuild = nextHoverBuild;
            hoverWeapon = nextHoverWeapon;
            hoverAttachment = nextHoverAttachment;
            hoverSlot = nextHoverSlot;

            var def = loadout.GetDefinition(tab);
            if (preview != null && def != null)
                preview.Render(ShownDefinition(def), hoverValid ? hoverBuild : mods.GetBuild(tab), mods.Catalog);
        }

        private WeaponDefinition ShownDefinition(WeaponDefinition current) => hoverValid && hoverWeapon != null ? hoverWeapon : current;

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            if (white != null) Destroy(white);
            if (circle != null) Destroy(circle);
        }

        // ══════════════════════════════════════════════════
        // 그리기
        // ══════════════════════════════════════════════════

        private void OnGUI()
        {
            if (!open || mods == null || loadout == null) return;
            GUI.depth = -1000;   // 다른 IMGUI(사격장 안내 등)보다 위에
            BuildStyles();
            if (Event.current.type == EventType.Layout)
            {
                nextHoverValid = false;
                nextHoverWeapon = null;
                nextHoverAttachment = null;
                nextHoverSlot = null;
            }

            var previous = GUI.matrix;
            float scale = Mathf.Min(Screen.width / RefW, Screen.height / RefH);
            float w = Screen.width / scale, h = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float ox = (w - RefW) * 0.5f, oy = (h - RefH) * 0.5f;   // 화면비가 다르면 가운데 정렬
            try
            {
                Fill(new Rect(0, 0, w, h), Background);
                GUI.BeginGroup(new Rect(ox, oy, RefW, RefH));
                try { DrawScreen(); }
                finally { GUI.EndGroup(); }
            }
            finally
            {
                GUI.matrix = previous;
            }
        }

        private void DrawScreen()
        {
            var catalog = mods.Catalog;
            var def = loadout.GetDefinition(tab);
            var shown = def != null ? ShownDefinition(def) : null;

            // ── 제목 + 탭 ──
            GUI.Label(new Rect(90, 36, 1000, 70), (shown != null ? shown.DisplayName : "무기") + "  정비", title);
            Fill(new Rect(0, 108, 640, 1), new Color(1f, 1f, 1f, 0.25f));
            if (Tab(new Rect(90, 122, 150, 40), "주무기", tab == WeaponSlot.Primary)) SwitchTab(WeaponSlot.Primary);
            if (Tab(new Rect(250, 122, 150, 40), "보조무기", tab == WeaponSlot.Secondary)) SwitchTab(WeaponSlot.Secondary);

            // 주무장 선택
            if (tab == WeaponSlot.Primary && def != null && catalog.PrimaryWeapons.Count > 1)
            {
                float x = 460f;
                GUI.Label(new Rect(x, 122, 70, 40), "소총", statName);
                x += 60f;
                for (int i = 0; i < catalog.PrimaryWeapons.Count; i++)
                {
                    var weapon = catalog.PrimaryWeapons[i];
                    if (weapon == null) continue;
                    var r = new Rect(x, 122, 150, 40);
                    bool current = weapon == def;
                    if (Tab(r, weapon.DisplayName, current) && !current) { mods.RequestPrimaryWeapon((byte)i); openSlot = null; }
                    if (!current && r.Contains(Event.current.mousePosition))
                    {
                        nextHoverValid = true;
                        nextHoverWeapon = weapon;
                        nextHoverBuild = catalog.DefaultBuild(weapon);
                    }
                    x += 158f;
                }
            }

            // ── 미리보기 ──
            if (preview != null) GUI.DrawTexture(PreviewArea, preview.Texture, ScaleMode.StretchToFill, false);
            if (def == null) return;

            if (!def.HasAttachmentSlots || hoverWeapon != null)
            {
                if (!def.HasAttachmentSlots)
                    GUI.Label(new Rect(0, BottomRowY, RefW, 60), def.DisplayName + " — 개조할 수 없는 무기입니다.", center);
                DrawStats(def);
                DrawHints();
                HandlePreviewInput();
                return;
            }

            // 상자 배치는 실제 장착 상태로만 계산한다. 후보에 마우스를 올려 미리보기가 바뀔 때 다시 계산하면
            // 상자·목록이 마우스 밑에서 움직여 호버가 풀리고 → 원래대로 → 다시 호버 … 매 프레임 깜빡이며 클릭이 안 된다.
            if (!hoverValid || layoutDef != def || layout.Count == 0)
                BuildLayout(def, keepBoxes: openSlot.HasValue && layoutDef == def);
            var build = mods.GetBuild(tab);

            // 지시선 (마우스를 올린 슬롯 또는 펼친 슬롯)
            foreach (var s in layout)
            {
                bool hot = s.Box.Contains(Event.current.mousePosition) || openSlot == s.Config.slot;
                if (!hot || !s.HasAnchor) continue;
                Vector2 from = new Vector2(s.Box.center.x, s.Top ? s.Box.yMax : s.Box.y);
                Line(from, s.Anchor, new Color(1f, 1f, 1f, 0.6f), 2f);
                Dot(s.Anchor, Accent, 7f);
            }

            // 슬롯 상자
            int equipped = 0;
            foreach (var s in layout)
            {
                ushort index = build[s.Config.slot];
                var att = catalog.GetAttachment(index);
                if (att != null) equipped++;
                DrawSlotBox(s, att);
            }

            DrawStats(def, equipped, layout.Count);
            DrawHints();

            // 후보 목록 (맨 위에 그림)
            Rect listRect = default;
            if (openSlot.HasValue)
            {
                foreach (var s in layout)
                    if (s.Config.slot == openSlot.Value) { listRect = DrawCandidates(s, def, build); break; }
            }

            // 빈 곳 클릭 → 목록 닫기, 미리보기 드래그
            var e = Event.current;
            if (e.type == EventType.MouseDown && openSlot.HasValue && !listRect.Contains(e.mousePosition))
            {
                openSlot = null;
                e.Use();
            }
            HandlePreviewInput();
        }

        private void SwitchTab(WeaponSlot slot)
        {
            if (tab == slot) return;
            tab = slot;
            openSlot = null;
            layoutDef = null;
            if (preview != null) { preview.Yaw = WeaponPreviewStudio.DefaultYaw; preview.Pitch = WeaponPreviewStudio.DefaultPitch; }
        }

        private WeaponDefinition layoutDef;
        private readonly List<SlotLayout> previousLayout = new List<SlotLayout>();

        /// <summary>
        /// 슬롯을 장착 지점의 화면 x 순서대로 위·아래 줄에 배치한다.
        /// keepBoxes = 후보 목록이 열려 있는 동안: 상자 위치는 그대로 두고 지시점만 갱신 (장착 직후 목록이 튀지 않게).
        /// </summary>
        private void BuildLayout(WeaponDefinition def, bool keepBoxes)
        {
            previousLayout.Clear();
            previousLayout.AddRange(layout);
            layoutDef = def;
            layout.Clear();
            float boreY = preview != null ? preview.BoreY() : 0.5f;
            foreach (var config in def.AttachmentSlots)
            {
                if (config == null) continue;
                var s = new SlotLayout { Config = config };
                if (preview != null && preview.TryGetSlotAnchor(config, mods.Catalog, out Vector3 world) && preview.TryProject(world, out Vector2 uv))
                {
                    s.HasAnchor = true;
                    s.Anchor = new Vector2(PreviewArea.x + uv.x * PreviewArea.width, PreviewArea.y + uv.y * PreviewArea.height);
                    s.Top = uv.y <= boreY + 0.02f;
                }
                else
                {
                    s.Anchor = PreviewArea.center;
                    s.Top = (int)config.slot % 2 == 0;
                }
                layout.Add(s);
            }
            // 한 줄에 몰리면 총열 축에 가장 가까운 슬롯부터 반대 줄로 옮긴다 (아래 줄은 스탯 칸 때문에 좁다)
            float boreScreenY = PreviewArea.y + boreY * PreviewArea.height;
            while (true)
            {
                int top = 0, bottom = 0;
                foreach (var l in layout) if (l.Top) top++; else bottom++;
                bool moveDown = top - bottom > 2;
                bool moveUp = bottom - top > 1;
                if (!moveDown && !moveUp) break;
                int best = -1;
                float bestDist = float.MaxValue;
                for (int i = 0; i < layout.Count; i++)
                {
                    if (layout[i].Top != moveDown) continue;
                    float dist = Mathf.Abs(layout[i].Anchor.y - boreScreenY);
                    if (dist < bestDist) { bestDist = dist; best = i; }
                }
                if (best < 0) break;
                var moved = layout[best];
                moved.Top = !moved.Top;
                layout[best] = moved;
            }
            Arrange(true, 90f, RefW - 90f, TopRowY);
            Arrange(false, 560f, RefW - 90f, BottomRowY);

            if (keepBoxes && previousLayout.Count == layout.Count)
            {
                for (int i = 0; i < layout.Count; i++)
                {
                    foreach (var old in previousLayout)
                    {
                        if (old.Config.slot != layout[i].Config.slot) continue;
                        var s = layout[i];
                        s.Box = old.Box;
                        s.Top = old.Top;
                        layout[i] = s;
                        break;
                    }
                }
            }
        }

        private void Arrange(bool top, float min, float max, float y)
        {
            var idx = new List<int>();
            for (int i = 0; i < layout.Count; i++) if (layout[i].Top == top) idx.Add(i);
            if (idx.Count == 0) return;
            idx.Sort((a, b) => layout[a].Anchor.x.CompareTo(layout[b].Anchor.x));
            float gap = 14f;
            float width = Mathf.Min(BoxW, (max - min - gap * (idx.Count - 1)) / idx.Count);
            var xs = new float[idx.Count];
            // 지시점 바로 위/아래에 두되 겹치지 않게: 왼→오로 밀고, 오른쪽 끝을 넘으면 오→왼으로 당긴다
            for (int k = 0; k < idx.Count; k++)
            {
                float ideal = layout[idx[k]].Anchor.x - width * 0.5f;
                float lo = k == 0 ? min : xs[k - 1] + width + gap;
                xs[k] = Mathf.Max(ideal, lo);
            }
            for (int k = idx.Count - 1; k >= 0; k--)
            {
                float hi = k == idx.Count - 1 ? max - width : xs[k + 1] - width - gap;
                xs[k] = Mathf.Max(min, Mathf.Min(xs[k], hi));
            }
            for (int k = 0; k < idx.Count; k++)
            {
                var s = layout[idx[k]];
                s.Box = new Rect(xs[k], y, width, BoxH);
                layout[idx[k]] = s;
            }
        }

        private void DrawSlotBox(SlotLayout s, WeaponAttachmentDefinition att)
        {
            var e = Event.current;
            bool hover = s.Box.Contains(e.mousePosition);
            bool selected = openSlot == s.Config.slot;
            Fill(s.Box, selected ? new Color(0.12f, 0.2f, 0.28f, 0.95f) : hover ? new Color(0.13f, 0.14f, 0.16f, 0.95f) : new Color(0.09f, 0.1f, 0.11f, 0.9f));
            if (selected) Outline(s.Box, Accent);
            else if (hover) Outline(s.Box, new Color(1f, 1f, 1f, 0.35f));

            GUI.Label(new Rect(s.Box.x + 14, s.Box.y + 6, s.Box.width - 40, 28), WeaponAttachmentSlotNames.Korean(s.Config.slot), slotName);
            GUI.Label(new Rect(s.Box.x + 14, s.Box.y + 34, s.Box.width - 40, 26), att != null ? att.DisplayName : "없음", att != null ? partName : partEmpty);
            if (att != null) Dot(new Vector2(s.Box.xMax - 18, s.Box.y + 20), Orange);

            if (hover)
            {
                nextHoverSlot = s.Config.slot;
                if (att != null && !openSlot.HasValue) nextHoverAttachment = att;
            }
            if (e.type == EventType.MouseDown && hover)
            {
                if (e.button == 0) openSlot = selected ? (WeaponAttachmentSlot?)null : s.Config.slot;
                else if (e.button == 1 && s.Config.allowEmpty && att != null) mods.RequestAttachment(tab, s.Config.slot, WeaponBuild.Empty);
                e.Use();
            }
        }

        /// <returns>목록 영역 (빈 곳 클릭 판정용, 상자 포함)</returns>
        private Rect DrawCandidates(SlotLayout s, WeaponDefinition def, WeaponBuild build)
        {
            var catalog = mods.Catalog;
            candidateBuffer.Clear();
            if (s.Config.allowEmpty) candidateBuffer.Add(WeaponBuild.Empty);
            for (int i = 0; i < catalog.Attachments.Count; i++)
                if (catalog.Attachments[i] != null && catalog.Attachments[i].FitsSlot(s.Config)) candidateBuffer.Add((ushort)i);

            float width = Mathf.Max(s.Box.width, 320f);
            float height = candidateBuffer.Count * ItemH + 8f;
            float x = Mathf.Clamp(s.Box.x, 20f, RefW - width - 20f);
            float y = s.Top ? s.Box.yMax + 4f : s.Box.y - height - 4f;
            var area = new Rect(x, y, width, height);
            Fill(area, new Color(0.06f, 0.07f, 0.08f, 0.98f));
            Outline(area, new Color(Accent.r, Accent.g, Accent.b, 0.6f));

            var e = Event.current;
            ushort equipped = build[s.Config.slot];
            for (int k = 0; k < candidateBuffer.Count; k++)
            {
                ushort index = candidateBuffer[k];
                var att = catalog.GetAttachment(index);
                var r = new Rect(x + 4, y + 4 + k * ItemH, width - 8, ItemH - 4);
                bool current = equipped == index;
                bool possible = mods.PreviewEquip(tab, s.Config.slot, index, out WeaponBuild result);
                bool hover = r.Contains(e.mousePosition);
                if (hover || current) Fill(r, current ? new Color(0.16f, 0.26f, 0.36f, 1f) : new Color(1f, 1f, 1f, 0.07f));
                GUI.Label(new Rect(r.x + 12, r.y, r.width - 40, r.height), att != null ? att.DisplayName : "없음", current ? itemOn : possible ? item : itemOff);
                if (current) Dot(new Vector2(r.xMax - 16, r.center.y), Orange);

                if (hover)
                {
                    nextHoverSlot = s.Config.slot;
                    nextHoverAttachment = att;
                    if (!current && possible)
                    {
                        nextHoverValid = true;
                        nextHoverBuild = result;
                    }
                }
                if (hover && e.type == EventType.MouseDown && e.button == 0)
                {
                    if (!current && possible) mods.RequestAttachment(tab, s.Config.slot, index);
                    e.Use();
                }
            }
            // 상자 자체 클릭(다시 누르면 닫기)은 DrawSlotBox 가 처리하므로 영역에 포함
            Rect union = Rect.MinMaxRect(Mathf.Min(area.xMin, s.Box.xMin), Mathf.Min(area.yMin, s.Box.yMin),
                Mathf.Max(area.xMax, s.Box.xMax), Mathf.Max(area.yMax, s.Box.yMax));
            return union;
        }

        // ── 스탯 ─────────────────────────────────────────

        private void DrawStats(WeaponDefinition def, int equipped = -1, int total = 0)
        {
            var current = mods.GetStats(tab);
            if (current.Definition == null) return;
            WeaponEffectiveStats next = null;
            if (hoverValid)
                next = new WeaponEffectiveStats(hoverWeapon != null ? hoverWeapon : def, hoverBuild, mods.Catalog);

            float x = 90f, y = 830f;
            if (equipped >= 0)
            {
                GUI.Label(new Rect(x, y - 44, 200, 34), "장착 " + equipped + "/" + total, slotName);
                for (int i = 0; i < total; i++)
                    Dot(new Vector2(x + 150 + i * 22, y - 27), i < equipped ? Orange : new Color(1f, 1f, 1f, 0.2f), 7f);
            }
            Fill(new Rect(x - 10, y - 6, 430, 186), new Color(0f, 0f, 0f, 0.35f));
            StatBar(ref y, x, "정확도", Accuracy(current), next != null ? Accuracy(next) : (float?)null);
            StatBar(ref y, x, "반동 제어", Control(current), next != null ? Control(next) : (float?)null);
            StatBar(ref y, x, "조준 속도", AimSpeed(current), next != null ? AimSpeed(next) : (float?)null);
            StatBar(ref y, x, "기동성", Mobility(current), next != null ? Mobility(next) : (float?)null);
            StatBar(ref y, x, "재장전", Reload(current), next != null ? Reload(next) : (float?)null);
            StatBar(ref y, x, "탄창", current.MagazineSize / 60f, next != null ? next.MagazineSize / 60f : (float?)null);

            // 마우스를 올린 부착물 설명 (오른쪽 아래)
            var info = hoverAttachment;
            if (info != null)
            {
                var r = new Rect(RefW - 560f, 920f, 470f, 100f);
                GUI.Label(new Rect(r.x, r.y, r.width, 30), info.DisplayName, descTitle);
                string extra = info.Modifiers.magnification > 1f ? "  ·  " + info.Modifiers.magnification.ToString("0.#") + "배율" : "";
                GUI.Label(new Rect(r.x, r.y + 32, r.width, 64), info.Description + extra, descText);
            }
            else if (next != null && next.Definition != current.Definition)
            {
                GUI.Label(new Rect(RefW - 560f, 920f, 470f, 30), next.Definition.DisplayName + " 으로 교체 (기본 구성)", descTitle);
            }
        }

        // 기준 무기 값(배율 1) = 막대 55%
        private static float Accuracy(WeaponEffectiveStats s)
        {
            float aimRel = s.AimSpreadMultiplier / Mathf.Max(0.01f, s.Definition.AimSpreadMultiplier);
            return 0.55f / Mathf.Sqrt(Mathf.Max(0.01f, s.HipSpreadMultiplier * aimRel));
        }
        private static float Control(WeaponEffectiveStats s)
        {
            float recovery = s.RecoilRecovery / Mathf.Max(0.01f, s.Definition.RecoilRecovery);
            return 0.55f / Mathf.Sqrt(Mathf.Max(0.01f, s.RecoilPitchMultiplier * s.RecoilYawMultiplier)) * Mathf.Pow(recovery, 0.3f);
        }
        private static float AimSpeed(WeaponEffectiveStats s) => 0.55f * s.Definition.AimTime / Mathf.Max(0.01f, s.AimTime);
        private static float Mobility(WeaponEffectiveStats s)
        {
            float move = s.AimMoveSpeedMultiplier / Mathf.Max(0.01f, s.Definition.AimMoveSpeedMultiplier);
            float draw = s.Definition.DrawTime / Mathf.Max(0.01f, s.DrawTime);
            return 0.55f * move * Mathf.Sqrt(draw);
        }
        private static float Reload(WeaponEffectiveStats s) => 0.55f * s.Definition.ReloadTime / Mathf.Max(0.01f, s.ReloadTime);

        private void StatBar(ref float y, float x, string name, float value, float? next)
        {
            GUI.Label(new Rect(x, y, 110, 26), name, statName);
            var bar = new Rect(x + 120, y + 11, 280, 4);
            Fill(bar, new Color(1f, 1f, 1f, 0.12f));
            float a = Mathf.Clamp01(value), b = next.HasValue ? Mathf.Clamp01(next.Value) : a;
            float lo = Mathf.Min(a, b);
            Fill(new Rect(bar.x, bar.y, bar.width * lo, bar.height), new Color(0.85f, 0.87f, 0.9f));
            if (b > a + 0.002f) Fill(new Rect(bar.x + bar.width * a, bar.y, bar.width * (b - a), bar.height), new Color(0.35f, 0.9f, 0.4f));
            else if (b < a - 0.002f) Fill(new Rect(bar.x + bar.width * b, bar.y, bar.width * (a - b), bar.height), new Color(0.95f, 0.3f, 0.28f));
            y += 29f;
        }

        private void DrawHints()
        {
            GUI.Label(new Rect(90, 1030, 1400, 30),
                "Esc  닫기      좌클릭  선택      우클릭  해제      드래그  회전      더블클릭  시점 초기화", hint);
        }

        private void HandlePreviewInput()
        {
            var e = Event.current;
            if (preview == null) return;
            if (e.type == EventType.MouseDown && e.button == 0 && PreviewArea.Contains(e.mousePosition))
            {
                if (Time.unscaledTime - lastClickTime < 0.3f)
                {
                    preview.Yaw = WeaponPreviewStudio.DefaultYaw;
                    preview.Pitch = WeaponPreviewStudio.DefaultPitch;
                }
                lastClickTime = Time.unscaledTime;
                dragging = true;
                e.Use();
            }
            else if (e.type == EventType.MouseUp) dragging = false;
            else if (e.type == EventType.MouseDrag && dragging)
            {
                preview.Yaw += e.delta.x * 0.4f;
                preview.Pitch = Mathf.Clamp(preview.Pitch + e.delta.y * 0.3f, -60f, 60f);
                e.Use();
            }
        }

        // ── 그리기 도구 ───────────────────────────────────

        private bool Tab(Rect r, string text, bool on)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            if (on) Fill(new Rect(r.x, r.yMax - 3, r.width, 3), Accent);
            if (hover && !on) Fill(r, new Color(1f, 1f, 1f, 0.06f));
            GUI.Label(r, text, on ? tabOn : tabStyle);
            var e = Event.current;
            if (hover && e.type == EventType.MouseDown && e.button == 0) { e.Use(); return true; }
            return false;
        }

        private void Fill(Rect r, Color c)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = old;
        }

        private void Outline(Rect r, Color c)
        {
            Fill(new Rect(r.x, r.y, r.width, 1), c);
            Fill(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            Fill(new Rect(r.x, r.y, 1, r.height), c);
            Fill(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }

        private void Dot(Vector2 center, Color c, float radius = 6f)
        {
            if (Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, c.a * 0.35f);
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2, radius * 2), circle);
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius * 0.6f, center.y - radius * 0.6f, radius * 1.2f, radius * 1.2f), circle);
            GUI.color = old;
        }

        /// <summary>
        /// 두 점을 잇는 선. GUIUtility.RotateAroundPivot 은 GUI.matrix 배율·BeginGroup 오프셋이 있으면 회전 중심이 어긋나
        /// 선이 엉뚱한 방향으로 그려지므로, 회전 없이 선을 따라 작은 사각형을 촘촘히 찍는다 (수평·수직이면 사각형 하나).
        /// </summary>
        private void Line(Vector2 a, Vector2 b, Color c, float width)
        {
            if (Event.current.type != EventType.Repaint) return;
            Vector2 d = b - a;
            float length = d.magnitude;
            if (length < 0.5f) return;
            float h = width * 0.5f;
            if (Mathf.Abs(d.x) < 0.01f || Mathf.Abs(d.y) < 0.01f)
            {
                Fill(Rect.MinMaxRect(Mathf.Min(a.x, b.x) - h, Mathf.Min(a.y, b.y) - h, Mathf.Max(a.x, b.x) + h, Mathf.Max(a.y, b.y) + h), c);
                return;
            }
            int steps = Mathf.CeilToInt(length / Mathf.Max(0.75f, width * 0.6f));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = a + d * (i / (float)steps);
                Fill(new Rect(p.x - h, p.y - h, width, width), c);
            }
        }

        private void BuildStyles()
        {
            if (white == null)
            {
                white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                white.SetPixel(0, 0, Color.white);
                white.Apply();
            }
            if (circle == null)
            {
                const int n = 32;
                circle = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude;
                    circle.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(n * 0.5f - d)));
                }
                circle.Apply();
            }
            if (title != null) return;
            GUIStyle Label(int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal) =>
                new GUIStyle(GUI.skin.label) { font = font, fontSize = size, alignment = anchor, fontStyle = style, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = color } };

            title = Label(54, new Color(0.86f, 0.9f, 0.95f));
            tabStyle = Label(19, new Color(0.7f, 0.72f, 0.75f), TextAnchor.MiddleCenter);
            tabOn = Label(19, Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            slotName = Label(19, Accent);
            partName = Label(17, Color.white);
            partEmpty = Label(17, new Color(1f, 1f, 1f, 0.35f));
            item = Label(18, Color.white);
            itemOn = Label(18, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            itemOff = Label(18, new Color(1f, 1f, 1f, 0.3f));
            statName = Label(17, new Color(0.75f, 0.78f, 0.82f));
            statValue = Label(17, Color.white);
            hint = Label(17, new Color(0.7f, 0.72f, 0.75f));
            descTitle = Label(21, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            descText = Label(16, new Color(0.78f, 0.8f, 0.83f));
            descText.wordWrap = true;
            descText.alignment = TextAnchor.UpperLeft;
            center = Label(22, new Color(0.8f, 0.82f, 0.85f), TextAnchor.MiddleCenter);
        }
    }
}
