using UnityEngine;

namespace OskarMike.Weapons
{
    /// <summary>
    /// 배율 조준경 접안 렌즈 모양 (인스펙터에서 편집). 같은 오브젝트의 <see cref="WeaponPointMarker"/>(ScopeLens)·MeshFilter 와 함께 쓴다.
    ///
    /// - 다각형: 변 개수·크기(중심→꼭짓점)·회전·가로세로 배율·위치로 렌즈 메시를 만든다 (원 = 변 48 개 정도).
    /// - 모델 형상: <see cref="modelShape"/> 메시를 그대로 쓴다 (빌더가 모델 유리에서 잘라 냄, 직접 만든 메시도 가능).
    /// 결과는 <see cref="lensMesh"/> 에셋에 쓴다. 조준경마다 렌즈 메시 에셋이 따로 있어야 한다.
    ///
    /// 에디터: 값을 바꾸면 다음 에디터 틱에 다시 만든다. "에디터 미리보기"를 켜면 실행하지 않아도 렌즈에 테스트 화면·레티클·비네트가 보인다.
    /// 실행 중: 1인칭 총에 붙은 사본에서 값을 바꾸면 바로 다시 만든다 (조준한 채로 맞추기).
    ///          값은 실행을 멈추면 되돌아가므로 인스펙터의 "조정값을 프리팹에 저장" 버튼으로 프리팹에 옮긴다.
    /// UV 는 렌즈를 감싸는 정사각형(반폭 = 마커 반지름) 평면 투영. 정점 색 R = 테두리까지 비율(0 중심 ~ 1 테두리), G = 비네트 시작 (셰이더용).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(WeaponPointMarker))]
    public sealed class ScopeLensShape : MonoBehaviour
    {
        public enum ShapeMode { Polygon, ModelMesh }

        [Tooltip("다각형 = 아래 값으로 생성, 모델 형상 = Model Shape 메시를 그대로 사용")]
        public ShapeMode mode = ShapeMode.Polygon;
        [Tooltip("변 개수 (4 = 사각형, 8 = 팔각형, 48 이상 = 사실상 원)")]
        [Range(3, 96)] public int sides = 8;
        [Tooltip("중심에서 꼭짓점까지 거리 (m)")]
        [Min(0.001f)] public float radius = 0.02f;
        [Tooltip("회전 (도). 0 = 꼭짓점이 오른쪽(→ 8각형이면 위·아래·좌·우가 꼭짓점)")]
        [Range(-180f, 180f)] public float rotation;
        [Tooltip("가로·세로 배율 (타원·직사각 렌즈)")]
        public Vector2 scale = Vector2.one;
        [Tooltip("렌즈 중심 이동 (m, 조준선 기준). 확대 영상 중심은 조준선 그대로라 크게 옮기지 말 것")]
        public Vector2 offset;
        [Tooltip("테두리 비네트 시작 위치 (0~1, 1 = 비네트 없음)")]
        [Range(0f, 1f)] public float vignetteStart = 0.8f;

        [Header("미리보기")]
        [Tooltip("실행하지 않을 때 렌즈에 테스트 화면을 띄운다 (레티클·비네트·모양 확인용, 저장되는 값은 바뀌지 않음)")]
        public bool editorPreview;

        [Header("에셋")]
        [Tooltip("이 렌즈가 쓰는 메시 에셋 (편집하면 이 에셋 내용이 바뀜)")]
        public Mesh lensMesh;
        [Tooltip("모델 형상 모드에서 복사할 원본")]
        public Mesh modelShape;

        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int VisibilityId = Shader.PropertyToID("_Visibility");
        private static Texture2D testPattern;
        private MaterialPropertyBlock block;
        private int builtHash;

        /// <summary>렌즈를 감싸는 정사각형 반폭 (마커 반지름·UV 기준).</summary>
        public float HalfSize
        {
            get
            {
                if (mode == ShapeMode.ModelMesh && modelShape != null)
                {
                    Bounds b = modelShape.bounds;
                    return Mathf.Max(Mathf.Abs(b.min.x), Mathf.Abs(b.max.x), Mathf.Abs(b.min.y), Mathf.Abs(b.max.y), 0.001f);
                }
                float r = radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                return r + Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y));
            }
        }

        /// <summary>모양 값만 복사 (에셋 참조·미리보기 제외).</summary>
        public void CopyShapeFrom(ScopeLensShape src)
        {
            mode = src.mode;
            sides = src.sides;
            radius = src.radius;
            rotation = src.rotation;
            scale = src.scale;
            offset = src.offset;
            vignetteStart = src.vignetteStart;
        }

        private int ShapeHash()
        {
            unchecked
            {
                int h = (int)mode;
                h = h * 31 + sides;
                h = h * 31 + radius.GetHashCode();
                h = h * 31 + rotation.GetHashCode();
                h = h * 31 + scale.GetHashCode();
                h = h * 31 + offset.GetHashCode();
                h = h * 31 + vignetteStart.GetHashCode();
                h = h * 31 + (modelShape != null ? modelShape.GetInstanceID() : 0);
                return h;
            }
        }

        private void OnEnable()
        {
            builtHash = ShapeHash();
            ApplyEditorPreview();
        }

        private void OnDisable()
        {
            if (!Application.isPlaying) ClearPreview();
        }

        // 실행 중 실시간 조정: 값이 바뀌면 바로 다시 만든다
        private void Update()
        {
            if (!Application.isPlaying) return;
            int h = ShapeHash();
            if (h == builtHash) return;
            builtHash = h;
            Rebuild();
        }

        /// <summary>현재 설정으로 렌즈 메시를 채운다.</summary>
        public void Rebuild()
        {
            var filter = GetComponent<MeshFilter>();
            if (lensMesh == null) return;
            float half = HalfSize;

            if (mode == ShapeMode.ModelMesh && modelShape != null)
            {
                if (!CopyModel(half)) BuildPolygon(half);
            }
            else BuildPolygon(half);

            lensMesh.RecalculateBounds();
            filter.sharedMesh = lensMesh;
            var marker = GetComponent<WeaponPointMarker>();
            marker.kind = WeaponPointKind.ScopeLens;
            marker.radius = half;
            builtHash = ShapeHash();
        }

        private void BuildPolygon(float half)
        {
            int n = Mathf.Clamp(sides, 3, 96);
            var verts = new Vector3[n + 1];
            var colors = new Color[n + 1];
            var uvs = new Vector2[n + 1];
            var normals = new Vector3[n + 1];
            var tris = new int[n * 3];
            verts[0] = new Vector3(offset.x, offset.y, 0f);
            colors[0] = new Color(0f, vignetteStart, 0f, 1f);
            for (int i = 0; i < n; i++)
            {
                float a = (rotation + 360f * i / n) * Mathf.Deg2Rad;
                verts[i + 1] = new Vector3(offset.x + Mathf.Cos(a) * radius * scale.x, offset.y + Mathf.Sin(a) * radius * scale.y, 0f);
                colors[i + 1] = new Color(1f, vignetteStart, 0f, 1f);
                // 앞면이 -Z(눈 쪽): 눈에서 보면 시계 방향
                tris[i * 3] = 0;
                tris[i * 3 + 1] = (i + 1) % n + 1;
                tris[i * 3 + 2] = i + 1;
            }
            for (int i = 0; i <= n; i++)
            {
                uvs[i] = new Vector2(verts[i].x / (2f * half) + 0.5f, verts[i].y / (2f * half) + 0.5f);
                normals[i] = Vector3.back;
            }
            lensMesh.Clear();
            lensMesh.vertices = verts;
            lensMesh.uv = uvs;
            lensMesh.colors = colors;
            lensMesh.normals = normals;
            lensMesh.triangles = tris;
        }

        /// <summary>모델 형상 복사. 읽기 불가 메시(FBX)도 읽는다 (에디터). 실패하면 false.</summary>
        private bool CopyModel(float half)
        {
            Vector3[] verts;
            int[] tris;
            if (modelShape.isReadable)
            {
                verts = modelShape.vertices;
                tris = modelShape.triangles;
            }
            else
            {
                using (var data = Mesh.AcquireReadOnlyMeshData(modelShape))
                {
                    var md = data[0];
                    var v = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp);
                    md.GetVertices(v);
                    verts = v.ToArray();
                    v.Dispose();
                    int count = 0;
                    for (int s = 0; s < md.subMeshCount; s++) count += md.GetSubMesh(s).indexCount;
                    tris = new int[count];
                    int at = 0;
                    for (int s = 0; s < md.subMeshCount; s++)
                    {
                        var idx = new Unity.Collections.NativeArray<int>(md.GetSubMesh(s).indexCount, Unity.Collections.Allocator.Temp);
                        md.GetIndices(idx, s);
                        for (int k = 0; k < idx.Length; k++) tris[at + k] = idx[k];
                        at += idx.Length;
                        idx.Dispose();
                    }
                }
            }
            if (verts.Length == 0 || tris.Length < 3) return false;

            var colors = new Color[verts.Length];
            var uvs = new Vector2[verts.Length];
            var normals = new Vector3[verts.Length];
            float max = 0f;
            foreach (var p in verts) max = Mathf.Max(max, new Vector2(p.x, p.y).magnitude);
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i].z = 0f;   // 평면으로
                colors[i] = new Color(max > 0f ? new Vector2(verts[i].x, verts[i].y).magnitude / max : 0f, vignetteStart, 0f, 1f);
                uvs[i] = new Vector2(verts[i].x / (2f * half) + 0.5f, verts[i].y / (2f * half) + 0.5f);
                normals[i] = Vector3.back;
            }
            lensMesh.Clear();
            lensMesh.vertices = verts;
            lensMesh.uv = uvs;
            lensMesh.colors = colors;
            lensMesh.normals = normals;
            lensMesh.triangles = tris;
            return true;
        }

        // ── 에디터 미리보기 ──────────────────────────────

        private void ApplyEditorPreview()
        {
            if (Application.isPlaying) return;
            if (!editorPreview) { ClearPreview(); return; }
            var r = GetComponent<Renderer>();
            if (r == null) return;
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            block.SetTexture(MainTexId, TestPattern());
            block.SetFloat(VisibilityId, 1f);
            r.SetPropertyBlock(block);
        }

        private void ClearPreview()
        {
            var r = GetComponent<Renderer>();
            if (r != null) r.SetPropertyBlock(null);
        }

        /// <summary>하늘·지평선·격자 테스트 화면 (확대 영상 대신).</summary>
        private static Texture2D TestPattern()
        {
            if (testPattern != null) return testPattern;
            const int n = 256;
            testPattern = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                name = "렌즈 테스트 화면"
            };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = y / (float)(n - 1);
                Color c = v > 0.5f
                    ? Color.Lerp(new Color(0.55f, 0.68f, 0.8f), new Color(0.3f, 0.45f, 0.65f), (v - 0.5f) * 2f)
                    : Color.Lerp(new Color(0.35f, 0.3f, 0.22f), new Color(0.5f, 0.45f, 0.35f), v * 2f);
                bool grid = x % 32 == 0 || y % 32 == 0;
                if (grid) c *= 0.8f;
                if (Mathf.Abs(y - n / 2) < 1) c = new Color(0.9f, 0.9f, 0.9f);
                px[y * n + x] = c;
            }
            testPattern.SetPixels32(px);
            testPattern.Apply();
            return testPattern;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (Application.isPlaying) return;   // 실행 중에는 Update 가 처리
            // OnValidate 안에서는 메시·에셋 수정이 제한되므로 다음 에디터 틱에서 갱신
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                ApplyEditorPreview();
                if (lensMesh == null || !UnityEditor.AssetDatabase.Contains(lensMesh)) return;
                if (ShapeHash() == builtHash && lensMesh.vertexCount > 0) return;
                Rebuild();
                UnityEditor.EditorUtility.SetDirty(lensMesh);
                UnityEditor.EditorUtility.SetDirty(GetComponent<WeaponPointMarker>());
            };
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.matrix = transform.localToWorldMatrix;
            if (mode == ShapeMode.Polygon)
            {
                int n = Mathf.Clamp(sides, 3, 96);
                for (int i = 0; i < n; i++)
                {
                    float a0 = (rotation + 360f * i / n) * Mathf.Deg2Rad, a1 = (rotation + 360f * (i + 1) / n) * Mathf.Deg2Rad;
                    Gizmos.DrawLine(new Vector3(offset.x + Mathf.Cos(a0) * radius * scale.x, offset.y + Mathf.Sin(a0) * radius * scale.y, 0f),
                                    new Vector3(offset.x + Mathf.Cos(a1) * radius * scale.x, offset.y + Mathf.Sin(a1) * radius * scale.y, 0f));
                }
            }
            float h = HalfSize;
            Gizmos.color = new Color(0f, 1f, 1f, 0.3f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(h * 2f, h * 2f, 0f));
        }
#endif
    }
}
