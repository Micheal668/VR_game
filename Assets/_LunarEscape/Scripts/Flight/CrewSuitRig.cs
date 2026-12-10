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
        public Transform[] Bones => bones;
        public SkinnedMeshRenderer Body => body;
        public SkinnedMeshRenderer Helmet => helmet;
        public bool ImportedSkeleton => importedSkeleton;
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
