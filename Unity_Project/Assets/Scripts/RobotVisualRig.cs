using System;
using UnityEngine;

namespace RLPickPlace
{
    /// <summary>
    /// Stable visual overlay for an imported URDF articulation. The source URDF still
    /// supplies joints, limits, inertia and collision geometry; this component only
    /// replaces mesh assets whose coordinate conventions are importer-dependent.
    /// </summary>
    [ExecuteAlways]
    public sealed class RobotVisualRig : MonoBehaviour
    {
        [SerializeField] private Transform[] anchors = Array.Empty<Transform>();
        [SerializeField] private Transform[] links = Array.Empty<Transform>();
        [SerializeField] private Transform[] linkCovers = Array.Empty<Transform>();
        [SerializeField] private Transform[] joints = Array.Empty<Transform>();
        [SerializeField] private Transform[] accentRings = Array.Empty<Transform>();
        [SerializeField] private Transform basePedestal;
        [SerializeField] private Transform palm;
        [SerializeField] private Transform leftFinger;
        [SerializeField] private Transform rightFinger;
        [SerializeField] private Transform leftFingerTip;
        [SerializeField] private Transform rightFingerTip;
        [SerializeField] private float linkRadius = 0.032f;

        private static readonly Vector3[] PreviewLocalPositions =
        {
            new(0f, 0f, 0f),
            new(0f, 0.18f, 0f),
            new(0f, 0.34f, 0.02f),
            new(0.05f, 0.48f, 0.10f),
            new(0.12f, 0.58f, 0.20f),
            new(0.18f, 0.65f, 0.32f),
            new(0.20f, 0.56f, 0.42f),
            new(0.18f, 0.44f, 0.50f),
            new(0.16f, 0.34f, 0.52f)
        };

        public void Configure(Transform[] jointAnchors, Material linkMaterial, Material jointMaterial)
        {
            anchors = jointAnchors ?? Array.Empty<Transform>();
            BuildVisuals(linkMaterial, jointMaterial);
            UpdateVisuals();
        }

        private void BuildVisuals(Material linkMaterial, Material jointMaterial)
        {
            Transform existing = transform.Find("StableRobotVisuals");
            if (existing != null) DestroyImmediate(existing.gameObject);

            GameObject root = new("StableRobotVisuals");
            root.transform.SetParent(transform, false);
            links = new Transform[Mathf.Max(0, anchors.Length - 1)];
            linkCovers = new Transform[links.Length];
            joints = new Transform[anchors.Length];
            accentRings = new Transform[anchors.Length];
            Material accentMaterial = new(jointMaterial)
            {
                name = "RobotAccentRuntimeMaterial",
                color = new Color(0.04f, 0.58f, 0.95f)
            };

            for (int i = 0; i < links.Length; i++)
            {
                GameObject link = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                link.name = $"VisualCarbonCore_{i + 1}";
                link.transform.SetParent(root.transform, false);
                RemoveCollider(link);
                link.GetComponent<Renderer>().sharedMaterial = jointMaterial;
                links[i] = link.transform;

                GameObject cover = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                cover.name = $"VisualWhiteOuterShell_{i + 1}";
                cover.transform.SetParent(root.transform, false);
                RemoveCollider(cover);
                cover.GetComponent<Renderer>().sharedMaterial = linkMaterial;
                linkCovers[i] = cover.transform;
            }

            for (int i = 0; i < joints.Length; i++)
            {
                GameObject joint = GameObject.CreatePrimitive(i == 0 ? PrimitiveType.Cylinder : PrimitiveType.Sphere);
                joint.name = $"VisualRoundedJointHousing_{i}";
                joint.transform.SetParent(root.transform, false);
                RemoveCollider(joint);
                joint.GetComponent<Renderer>().sharedMaterial = jointMaterial;
                joints[i] = joint.transform;

                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = $"VisualBlueAccentRing_{i}";
                ring.transform.SetParent(root.transform, false);
                RemoveCollider(ring);
                ring.GetComponent<Renderer>().sharedMaterial = accentMaterial;
                accentRings[i] = ring.transform;
            }

            basePedestal = CreatePart(root.transform, "VisualBasePedestal", PrimitiveType.Cylinder,
                jointMaterial, new Vector3(0.18f, 0.035f, 0.18f));
            palm = CreatePart(root.transform, "VisualGripperPalm", PrimitiveType.Cube,
                jointMaterial, new Vector3(0.115f, 0.038f, 0.065f));
            leftFinger = CreatePart(root.transform, "VisualLeftFinger", PrimitiveType.Cube,
                linkMaterial, new Vector3(0.018f, 0.095f, 0.026f));
            rightFinger = CreatePart(root.transform, "VisualRightFinger", PrimitiveType.Cube,
                linkMaterial, new Vector3(0.018f, 0.095f, 0.026f));
            leftFingerTip = CreatePart(root.transform, "VisualLeftRubberTip", PrimitiveType.Cube,
                jointMaterial, new Vector3(0.024f, 0.026f, 0.032f));
            rightFingerTip = CreatePart(root.transform, "VisualRightRubberTip", PrimitiveType.Cube,
                jointMaterial, new Vector3(0.024f, 0.026f, 0.032f));
        }

        private static Transform CreatePart(Transform parent, string name, PrimitiveType type,
            Material material, Vector3 scale)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localScale = scale;
            RemoveCollider(part);
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }

        private static void RemoveCollider(GameObject target)
        {
            Collider collider = target.GetComponent<Collider>();
            if (collider != null) DestroyImmediate(collider);
        }

        private void LateUpdate() => UpdateVisuals();

        private void UpdateVisuals()
        {
            if (anchors.Length == 0 || joints.Length != anchors.Length || links.Length != anchors.Length - 1)
                return;

            for (int i = 0; i < anchors.Length; i++)
            {
                if (anchors[i] == null || joints[i] == null) continue;
                Transform joint = joints[i];
                Vector3 jointPosition = GetAnchorPosition(i);
                joint.position = jointPosition;
                joint.rotation = Application.isPlaying ? anchors[i].rotation : Quaternion.identity;
                joint.localScale = i == 0
                    ? new Vector3(0.13f, 0.06f, 0.13f)
                    : Vector3.one * (linkRadius * (i == anchors.Length - 1 ? 2.35f : 2.8f));

                if (accentRings.Length == anchors.Length && accentRings[i] != null)
                {
                    Transform ring = accentRings[i];
                    ring.position = jointPosition;
                    ring.rotation = Quaternion.Euler(90f, 0f, 0f) * joint.rotation;
                    ring.localScale = i == 0
                        ? new Vector3(0.135f, 0.006f, 0.135f)
                        : new Vector3(linkRadius * 2.95f, 0.004f, linkRadius * 2.95f);
                }
            }

            for (int i = 0; i < links.Length; i++)
            {
                if (anchors[i] == null || anchors[i + 1] == null || links[i] == null) continue;
                Vector3 start = GetAnchorPosition(i);
                Vector3 end = GetAnchorPosition(i + 1);
                Vector3 direction = end - start;
                float length = direction.magnitude;
                Transform link = links[i];
                link.position = (start + end) * 0.5f;
                link.rotation = length > 0.0001f
                    ? Quaternion.FromToRotation(Vector3.up, direction)
                    : Quaternion.identity;
                link.localScale = new Vector3(linkRadius * 0.9f, Mathf.Max(0.001f, length * 0.5f), linkRadius * 0.9f);

                if (linkCovers.Length == links.Length && linkCovers[i] != null)
                {
                    Transform cover = linkCovers[i];
                    cover.position = (start + end) * 0.5f;
                    cover.rotation = link.rotation;
                    float coverRadius = (i == 0 || i == 3 || i == 5) ? linkRadius * 1.45f : linkRadius * 1.25f;
                    cover.localScale = new Vector3(coverRadius, Mathf.Max(0.001f, length * 0.42f), coverRadius);
                }
            }

            UpdateBase();
            UpdateGripper(GetAnchorPosition(anchors.Length - 1));
        }

        private Vector3 GetAnchorPosition(int index)
        {
            if (!Application.isPlaying && PreviewLocalPositions.Length == anchors.Length)
                return transform.TransformPoint(PreviewLocalPositions[index]);
            return anchors[index].position;
        }

        private void UpdateGripper(Vector3 handPosition)
        {
            if (palm == null || leftFinger == null || rightFinger == null) return;
            Quaternion rotation = Application.isPlaying && anchors[^1] != null
                ? anchors[^1].rotation
                : Quaternion.identity;
            palm.SetPositionAndRotation(handPosition, rotation);
            Vector3 leftOffset = rotation * new Vector3(-0.042f, -0.058f, 0f);
            Vector3 rightOffset = rotation * new Vector3(0.042f, -0.058f, 0f);
            leftFinger.SetPositionAndRotation(handPosition + leftOffset, rotation);
            rightFinger.SetPositionAndRotation(handPosition + rightOffset, rotation);
            if (leftFingerTip != null)
                leftFingerTip.SetPositionAndRotation(handPosition + rotation * new Vector3(-0.042f, -0.116f, 0f), rotation);
            if (rightFingerTip != null)
                rightFingerTip.SetPositionAndRotation(handPosition + rotation * new Vector3(0.042f, -0.116f, 0f), rotation);
        }

        private void UpdateBase()
        {
            if (basePedestal == null || anchors.Length == 0) return;
            Vector3 basePosition = GetAnchorPosition(0);
            basePedestal.position = basePosition + transform.up * -0.025f;
            basePedestal.rotation = Quaternion.identity;
            basePedestal.localScale = new Vector3(0.17f, 0.035f, 0.17f);
        }
    }
}
