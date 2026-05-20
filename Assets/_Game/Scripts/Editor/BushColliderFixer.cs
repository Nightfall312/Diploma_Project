using UnityEditor;
using UnityEngine;

public static class BushColliderFixer
{
    [MenuItem("Tools/Fix Bush Colliders")]
    static void FixBushColliders()
    {
        // Find all bush objects
        GameObject[] bushObjects = GameObject.FindGameObjectsWithTag("Bush");

        if (bushObjects.Length == 0)
        {
            Debug.LogWarning("No bush objects found.");
            return;
        }

        int fixedCount = 0;
        int removedCount = 0;

        foreach (GameObject go in bushObjects)
        {
            MeshCollider[] colliders = go.GetComponents<MeshCollider>();

            MeshCollider first = null;

            foreach (MeshCollider mc in colliders)
            {
                // Remove broken colliders
                if (mc.sharedMesh == null)
                {
                    Undo.DestroyObjectImmediate(mc);
                    removedCount++;
                    continue;
                }

                // Keep only one collider
                if (first == null)
                {
                    if (!mc.convex)
                    {
                        Undo.RecordObject(mc, "Fix Bush Collider");
                        mc.convex = true;
                        fixedCount++;
                    }

                    first = mc;
                }
                else
                {
                    Undo.DestroyObjectImmediate(mc);
                    removedCount++;
                }
            }
        }

        // Remove empty colliders from other bush objects
        GameObject[] allObjects =
            Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None);

        foreach (GameObject go in allObjects)
        {
            if (go.name.StartsWith("Bush_") && !go.CompareTag("Bush"))
            {
                MeshCollider mc = go.GetComponent<MeshCollider>();

                if (mc != null && mc.sharedMesh == null)
                {
                    Undo.DestroyObjectImmediate(mc);
                    removedCount++;
                }
            }
        }

        UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();

        Debug.Log(
            $"Fixed {fixedCount} bush colliders and removed {removedCount} bad colliders."
        );
    }
}