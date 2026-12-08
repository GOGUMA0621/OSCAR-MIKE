using UnityEditor;
using UnityEngine;

namespace OskarMike.Weapons.EditorTools
{
    /// <summary>
    /// <see cref="ScopeLensShape"/> 인스펙터: 기본 필드 + 실행 중 조정값을 프리팹에 저장 / 렌즈 메시 에셋 만들기.
    /// 실행을 멈추면 렌즈 메시 에셋을 프리팹 값으로 다시 만든다 (실행 중 조정이 에셋에 남아 프리팹 값과 어긋나지 않게).
    /// </summary>
    [CustomEditor(typeof(ScopeLensShape))]
    public sealed class ScopeLensShapeEditor : UnityEditor.Editor
    {
        private const string SearchFolder = "Assets/Prefabs/Weapons";

        public override void OnInspectorGUI()
        {
            var shape = (ScopeLensShape)target;
            if (Application.isPlaying)
                EditorGUILayout.HelpBox("실행 중: 값을 바꾸면 렌즈가 바로 바뀝니다 (조준한 채로 확인).\n멈추면 되돌아가므로 아래 버튼으로 프리팹에 저장하세요.", MessageType.Info);
            else
                EditorGUILayout.HelpBox("값을 바꾸면 렌즈 메시가 바로 다시 만들어집니다. '에디터 미리보기'로 레티클·비네트까지 확인할 수 있습니다.\n" +
                                        "조준한 화면으로 맞추려면 실행 → 정비대에서 조준경 장착 → 우클릭 조준 → Hierarchy 의 플레이어 카메라 아래 1인칭 총의 '접안 렌즈'를 선택해 조정.", MessageType.None);

            if (shape.lensMesh == null)
                EditorGUILayout.HelpBox("렌즈 메시 에셋(Lens Mesh)이 비어 있어 모양을 만들 수 없습니다. 아래 '새 렌즈 메시 에셋 만들기'를 누르거나 " +
                                        "이 조준경 전용 메시 에셋을 지정하세요. (컴포넌트를 다시 추가하면 비워집니다)", MessageType.Error);
            else if (shape.GetComponent<MeshFilter>().sharedMesh != shape.lensMesh)
                EditorGUILayout.HelpBox("MeshFilter 메시가 Lens Mesh 와 다릅니다. 값을 하나 바꾸면 자동으로 맞춰집니다.", MessageType.Warning);
            if (shape.mode == ScopeLensShape.ShapeMode.ModelMesh && shape.modelShape == null)
                EditorGUILayout.HelpBox("모델 형상 모드인데 Model Shape 가 비어 있어 다각형으로 만듭니다.", MessageType.Warning);

            DrawDefaultInspector();
            EditorGUILayout.Space();

            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                if (GUILayout.Button("조정값을 프리팹에 저장 (실행 중)"))
                {
                    int saved = SaveToPrefabs(shape);
                    Debug.Log(saved > 0
                        ? $"[ScopeLensShape] 렌즈 모양을 프리팹 {saved}개에 저장했습니다."
                        : "[ScopeLensShape] 같은 렌즈 메시를 쓰는 프리팹을 찾지 못했습니다.");
                }
            }
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                if (GUILayout.Button("새 렌즈 메시 에셋 만들기"))
                    CreateMeshAsset(shape);
            }
        }

        /// <summary>같은 렌즈 메시 에셋을 쓰는 프리팹들의 ScopeLensShape 에 모양 값을 저장.</summary>
        private static int SaveToPrefabs(ScopeLensShape source)
        {
            if (source.lensMesh == null) return 0;
            int saved = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { SearchFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var found = asset != null ? asset.GetComponentInChildren<ScopeLensShape>(true) : null;
                if (found == null || found.lensMesh != source.lensMesh) continue;

                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    foreach (var s in root.GetComponentsInChildren<ScopeLensShape>(true))
                    {
                        if (s.lensMesh != source.lensMesh) continue;
                        s.CopyShapeFrom(source);
                        s.modelShape = source.modelShape;
                        s.Rebuild();
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    saved++;
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            EditorUtility.SetDirty(source.lensMesh);
            AssetDatabase.SaveAssets();
            return saved;
        }

        private static void CreateMeshAsset(ScopeLensShape shape)
        {
            string path = EditorUtility.SaveFilePanelInProject("렌즈 메시 저장", "Mesh_OcularLens", "asset", "이 조준경 전용 렌즈 메시 에셋 위치");
            if (string.IsNullOrEmpty(path)) return;
            var mesh = new Mesh { name = "접안 렌즈" };
            AssetDatabase.CreateAsset(mesh, path);
            Undo.RecordObject(shape, "렌즈 메시 에셋 지정");
            shape.lensMesh = mesh;
            shape.Rebuild();
            EditorUtility.SetDirty(shape);
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
        }

        /// <summary>실행을 멈추면 렌즈 메시 에셋을 프리팹에 저장된 값으로 되돌린다.</summary>
        [InitializeOnLoadMethod]
        private static void HookPlayMode()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredEditMode) return;
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { SearchFolder }))
                {
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                    if (asset == null) continue;
                    foreach (var s in asset.GetComponentsInChildren<ScopeLensShape>(true))
                    {
                        if (s.lensMesh == null || !AssetDatabase.Contains(s.lensMesh)) continue;
                        s.Rebuild();
                        EditorUtility.SetDirty(s.lensMesh);
                    }
                }
            };
        }
    }
}
