using UnityEngine;

namespace LunarEscape
{
    // 同一套蒙皮身体先步行、穿门再坐下，坐姿完全重合后才交接给静态座椅模型。
    public sealed class LaunchCrewActor : MonoBehaviour
    {
        [SerializeField] private CrewSuitRig rig;
        [SerializeField] private Transform[] legs;
        [SerializeField] private Transform seated;
        [SerializeField] private Renderer seatedBody, seatedHelmet, firstPersonLap;
        private Transform[] poseBones;
        private Vector3 helmetCenter;
        private Vector3[] restPositions;
        private Quaternion[] restRotations;
        public bool Boarded { get; private set; }
        public float SitFraction { get; private set; }
        public Transform Seated => seated;

        public void Configure(CrewSuitRig model, Transform[] legJoints, Transform seat,
            Renderer body, Renderer helmet, Renderer lap)
        {
            rig = model; legs = legJoints; seated = seat;
            seatedBody = body; seatedHelmet = helmet; firstPersonLap = lap;
            RememberRestPose();
        }

        private void Awake() => RememberRestPose();

        private void RememberRestPose()
        {
            if (seatedHelmet != null) helmetCenter = seatedHelmet.GetComponent<MeshFilter>().sharedMesh.bounds.center;
            poseBones = new Transform[rig.Bones.Length + legs.Length];
            rig.Bones.CopyTo(poseBones, 0); legs.CopyTo(poseBones, rig.Bones.Length);
            restPositions = new Vector3[poseBones.Length]; restRotations = new Quaternion[poseBones.Length];
            for (int i = 0; i < poseBones.Length; i++)
            { restPositions[i] = poseBones[i].localPosition; restRotations[i] = poseBones[i].localRotation; }
        }

        public void Place(Vector3 feet, Quaternion facing, float distance, float stride, bool boarded, bool hideHelmet)
            => Place(feet, facing, distance, stride, boarded ? 1f : 0f, hideHelmet);

        public void Place(Vector3 feet, Quaternion facing, float distance, float stride, float seatedFraction, bool hideHelmet)
        {
            SitFraction = Mathf.Clamp01(seatedFraction);
            Boarded = SitFraction >= 1f;
            transform.SetPositionAndRotation(feet, facing);
            rig.Body.enabled = !Boarded;
            seated.gameObject.SetActive(Boarded);
            if (poseBones == null) RememberRestPose();
            for (int i = 0; i < poseBones.Length; i++)
            { poseBones[i].localPosition = restPositions[i]; poseBones[i].localRotation = restRotations[i]; }
            SetSeatShape(rig.Body, SitFraction); SetSeatShape(rig.Helmet, SitFraction);
            SetFirstPerson(hideHelmet);
            if (Boarded) return;
            stride *= 1f - SitFraction;
            float beat = distance * 5.8f;
            float swing = Mathf.Sin(beat) * stride;
            var hips = rig.Bones[0];
            var origin = hips.localPosition; origin.y += Mathf.Abs(swing) * .033f;
            hips.localPosition = origin;
            hips.localRotation *= Quaternion.Euler(0, -swing * 3, swing * 1.5f);
            rig.Bones[1].localRotation *= Quaternion.Euler(2 * stride, swing * 4, -swing);
            rig.Bones[3].localRotation *= Quaternion.Euler(swing * 20f, 0, 0);
            rig.Bones[6].localRotation *= Quaternion.Euler(-swing * 20f, 0, 0);
            for (int i = 0; i < 2; i++)
            {
                float phase = beat + i * Mathf.PI;
                legs[2*i].localRotation *= Quaternion.Euler(-Mathf.Sin(phase) * 22f * stride, 0, 0);
                legs[2*i+1].localRotation *= Quaternion.Euler(Mathf.Max(0, Mathf.Cos(phase)) * 32f * stride, 0, 0);
            }
        }

        public void ObserveInSeat(float elapsed, int station)
        {
            if (seatedHelmet == null) return;
            // 座椅、腰部与安全带不动；绕坐姿头盔自身中心扫视仪表，避免底部原点带来整身摆动。
            float t = Mathf.Max(0, elapsed - LaunchCinematic.BoardingEnd);
            var helmet = seatedHelmet.transform;
            Quaternion turn = Boarded ? Quaternion.Euler(2.4f * Mathf.Sin(t * (.51f + station * .06f)),
                (station == 0 ? 1 : -1) * (6 * Mathf.Sin(t * .37f) + 4 * Mathf.Sin(t * .19f)), 0) : Quaternion.identity;
            helmet.SetLocalPositionAndRotation(helmetCenter - turn * helmetCenter, turn);
        }

        private static void SetSeatShape(SkinnedMeshRenderer view, float fraction)
        {
            int shape = view.sharedMesh.GetBlendShapeIndex("SeatPose");
            if (shape >= 0) view.SetBlendShapeWeight(shape, fraction * 100f);
        }

        public void SetFirstPerson(bool value)
        {
            rig.Body.enabled = !Boarded && !value;
            rig.Helmet.enabled = !Boarded && !value;
            seatedHelmet.enabled = !value;
            if (seatedBody != null) seatedBody.enabled = !value;
            if (firstPersonLap != null) firstPersonLap.enabled = false;
        }
    }
}
