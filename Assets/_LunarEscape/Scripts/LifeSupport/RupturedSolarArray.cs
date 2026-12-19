using UnityEngine;

namespace LunarEscape
{
    // 四块板按材质合并在一起。仅在事故场景剔除受撞击的那一块，保留其余板和第一天的原始网格。
    public sealed class RupturedSolarArray : MonoBehaviour
    {
        [SerializeField] private MeshFilter[] bank;
        [SerializeField] private Transform damaged;
        [SerializeField] private GameObject surface;
        private Mesh[] originals, cut;
        public Transform Panel => damaged;

        public void Configure(Transform panel, MeshFilter[] geometry)
        {
            damaged = panel;
            surface = damaged.Find("Panel Surface").gameObject;
            bank = geometry;
        }

        private void Awake()
        {
            originals = new Mesh[bank.Length];
            cut = new Mesh[bank.Length];
            for (int i=0; i<bank.Length; ++i)
            {
                var filter = bank[i];
                var source = originals[i] = filter.sharedMesh;
                var mesh = cut[i] = Instantiate(source);
                var toPanel = damaged.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var vertices = source.vertices;
                var indices = source.triangles;
                int count = 0;
                for (int t=0;t<indices.Length;t+=3)
                {
                    var center = (vertices[indices[t]] + vertices[indices[t+1]] + vertices[indices[t+2]])/3;
                    var p = toPanel.MultiplyPoint3x4(center);
                    if (Mathf.Abs(p.x) < 1.89f && Mathf.Abs(p.z) < 2.98f) continue;
                    indices[count++] = indices[t];
                    indices[count++] = indices[t+1];
                    indices[count++] = indices[t+2];
                }
                mesh.SetTriangles(indices, 0, count, 0, false);
                mesh.UploadMeshData(true);
            }
        }

        private void OnEnable() => Switch(true);
        private void OnDisable() => Switch(false);

        private void Switch(bool broken)
        {
            if (surface != null) surface.SetActive(!broken);
            for (int i=0; i<bank.Length; ++i)
                if (bank[i] != null) bank[i].sharedMesh = broken ? cut[i] : originals[i];
        }

        private void OnDestroy()
        {
            if (cut != null) foreach (var mesh in cut) if (mesh != null) Destroy(mesh);
        }
    }
}
