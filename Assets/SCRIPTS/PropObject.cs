using UnityEngine;

public class PropObject : MonoBehaviour
{
    [Header("Identity")]
    [Tooltip("Must be unique. A world prop and its database entry share the same ID.")]
    public int propID;

    [Header("Visual")]
    [Tooltip("What players see when disguised. Leave empty to use this object itself.")]
    public GameObject propPrefab;

    [Header("Player controller size while disguised (baked in the editor)")]
    public float controllerHeight;
    public float controllerWidth;
    public Vector3 controllerCentre;

    public GameObject VisualSource => propPrefab != null ? propPrefab : gameObject;
    public bool HasControllerSize => controllerHeight > 0f && controllerWidth > 0f;

    // Right-click the component header in the Inspector -> "Recalculate Controller Size"
    [ContextMenu("Recalculate Controller Size")]
    public bool RecalculateControllerSize()
    {
        Transform root = VisualSource.transform;
        Matrix4x4 worldToRoot = root.worldToLocalMatrix;

        bool found = false;
        Bounds combined = new Bounds();

        foreach (Renderer r in VisualSource.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
                continue;

            Bounds local = r.localBounds;
            Matrix4x4 toRoot = worldToRoot * r.transform.localToWorldMatrix;

            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = local.center + new Vector3(
                    (i & 1) == 0 ? -local.extents.x : local.extents.x,
                    (i & 2) == 0 ? -local.extents.y : local.extents.y,
                    (i & 4) == 0 ? -local.extents.z : local.extents.z);

                Vector3 p = toRoot.MultiplyPoint3x4(corner);

                if (!found)
                {
                    combined = new Bounds(p, Vector3.zero);
                    found = true;
                }
                else
                {
                    combined.Encapsulate(p);
                }
            }
        }

        if (!found)
        {
            Debug.LogWarning($"PropObject '{name}': no renderers found, enter the controller size by hand.", this);
            return false;
        }

        Vector3 scale = root.lossyScale;
        Vector3 size = Vector3.Scale(combined.size,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));

        controllerHeight = size.y;
        controllerWidth = Mathf.Max(size.x, size.z);
        controllerCentre = Vector3.Scale(combined.center, scale);

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
        Debug.Log($"PropObject '{name}': height {controllerHeight:F2}, width {controllerWidth:F2}, centre {controllerCentre}", this);
        return true;
    }
}

