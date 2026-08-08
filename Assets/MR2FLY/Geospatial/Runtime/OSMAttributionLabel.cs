using UnityEngine;

namespace MR2FLY.Geospatial
{
    /// <summary>Identifies the OpenStreetMap-derived campus building layer.</summary>
    public sealed class OSMAttributionLabel : MonoBehaviour
    {
        private const string Attribution = "Campus building models: © OpenStreetMap contributors — openstreetmap.org/copyright";

        private void OnGUI()
        {
            const float width = 430f;
            const float height = 28f;
            Rect background = new Rect(Mathf.Max(8f, Screen.width - width - 8f), Mathf.Max(8f, Screen.height - height - 8f), width, height);
            GUI.Box(background, GUIContent.none);
            GUI.Label(new Rect(background.x + 8f, background.y + 4f, background.width - 16f, background.height - 8f), Attribution);
        }
    }
}
