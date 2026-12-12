using UnityEngine;

namespace LunarEscape
{
    // 动作使用语义关节槽；导入人物仍保留渲染器原有的完整骨架和蒙皮绑定。
    public sealed class CrewSuitRig : MonoBehaviour
    {
        [SerializeField] private Transform[] bones;
        [SerializeField] private SkinnedMeshRenderer body;
        [SerializeField] private SkinnedMeshRenderer helmet;
        [SerializeField] private bool importedSkeleton;
        [SerializeField] private CrewSuitRig standbyUniform;
        public Transform[] Bones => bones;
        public SkinnedMeshRenderer Body => body;
        public SkinnedMeshRenderer Helmet => helmet;
        public bool ImportedSkeleton => importedSkeleton;
        public void ConfigureStandby(CrewSuitRig prefab) => standbyUniform = prefab;

        // 单独安装的角色资源缺失时，保留同一个任务对象，把腕表和行走动画改绑到工程自带的站服。
        internal void EnsureVisibleUniform()
        {
            if (!importedSkeleton || standbyUniform == null || body == null) return;
            if (body.sharedMesh != null && body.sharedMaterial != null && body.sharedMaterial.shader != null &&
                body.sharedMaterial.shader.isSupported && body.sharedMaterial.shader.name != "Hidden/InternalErrorShader") return;
            var original = body;
            var model = Instantiate(standbyUniform, transform, false);
            model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            Configure(model.Bones, model.Body, model.Helmet);
            body.enabled = helmet.enabled = original.enabled;
            original.forceRenderingOff = true;
            var wardrobe = FindAnyObjectByType<CrewWardrobe>(FindObjectsInactive.Include);
            if (wardrobe != null) wardrobe.ReplaceUniform(original, body, helmet);
            Destroy(model);
        }
        // 旧宇航服只切换原有两个网格，避免波及根节点下的医疗口等任务物体。
        // 导入人物切换自身所有网格，但不包含挂在其下的另一个服装 rig。
        public Renderer[] Renderers => importedSkeleton
            ? System.Array.FindAll(GetComponentsInChildren<Renderer>(true),
                renderer => renderer.GetComponentInParent<CrewSuitRig>(true) == this)
            : System.Array.FindAll(new Renderer[] { body, helmet }, renderer => renderer != null);
        public void Configure(Transform[] joints, SkinnedMeshRenderer suit, SkinnedMeshRenderer head, bool imported = false)
        { bones = joints; body = suit; helmet = head; importedSkeleton = imported; }
    }
}
