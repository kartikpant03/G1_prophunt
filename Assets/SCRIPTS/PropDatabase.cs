using System.Collections.Generic;
using UnityEngine;

public class PropDatabase : MonoBehaviour
{
    public static PropDatabase Instance { get; private set; }
    public PropObject[] props;
    private readonly Dictionary<int, PropObject> lookup = new();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("PropDatabase: duplicate ignored.", this);
            Destroy(this);      // only this component, not the whole GameObject
            return;
        }

        Instance = this;
        BuildLookup();
    }
    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
    public bool TryGetProp(int propId, out PropObject prop)
    {
        return lookup.TryGetValue(propId, out prop);
    }
    private void BuildLookup()
    {
        lookup.Clear();

        if (props == null) return;

        for (int i = 0; i < props.Length; i++)
        {
            PropObject prop = props[i];

            if (prop == null)
            {
                Debug.LogError($"PropDatabase: entry {i} is empty.", this);
                continue;
            }

            if (lookup.ContainsKey(prop.propID))
            {
                Debug.LogError($"PropDatabase: '{prop.name}' reuses propID {prop.propID}, which belongs to '{lookup[prop.propID].name}'.", this);
                continue;
            }

            if (!prop.HasControllerSize)
                Debug.LogWarning($"PropDatabase: '{prop.name}' has no controller size. Run 'Recalculate Controller Size' on it.", prop);

            lookup.Add(prop.propID, prop);
        }
    }

    // Right-click the PropDatabase component -> "Recalculate All Controller Sizes"
    [ContextMenu("Recalculate All Controller Sizes")] private void RecalculateAll()
    {
        if (props == null) return;

        foreach (PropObject prop in props)
            if (prop != null)
                prop.RecalculateControllerSize();
    }
}
