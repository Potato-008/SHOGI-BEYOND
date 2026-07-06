using UnityEngine;
using TMPro;

namespace ShogiBeyond
{
    public sealed class ShogiPiece3D : MonoBehaviour
    {
#pragma warning disable 0649
        [SerializeField] private Renderer[] renderers;
        [SerializeField] private Component label;
        [SerializeField] private Component[] labelCharacters;
        [SerializeField] private Material bodyMaterial;
        [SerializeField] private Material senteMaterial;
        [SerializeField] private Material goteMaterial;
#pragma warning restore 0649

        public void Setup(string pieceLabel, bool isSente)
        {
            if (label != null && !string.IsNullOrEmpty(pieceLabel))
                SetLabelText(pieceLabel);
            if (labelCharacters != null && !string.IsNullOrEmpty(pieceLabel))
                SetLabelCharacters(pieceLabel);
            SetLabelColor(isSente ? new Color(0.08f, 0.95f, 1f, 1f) : new Color(1f, 0.18f, 0.48f, 1f));

            if (renderers == null)
                return;

            var accentMaterial = isSente ? senteMaterial : goteMaterial;
            foreach (var target in renderers)
            {
                if (target == null)
                    continue;

                var objectName = target.gameObject.name;
                if (objectName == "Label" || objectName.Contains("LabelChar"))
                    continue;

                if (objectName.Contains("TopInlay") || objectName.Contains("LabelPlate"))
                {
                    target.enabled = false;
                    continue;
                }

                target.enabled = true;
                var nextMaterial = objectName.Contains("EdgeGlow") || objectName.Contains("PieceFrame") ? accentMaterial : bodyMaterial;
                if (nextMaterial != null)
                    target.sharedMaterial = nextMaterial;
            }
        }

        private void SetLabelText(string pieceLabel)
        {
            if (label is TMP_Text tmpText)
            {
                tmpText.text = pieceLabel;
                tmpText.ForceMeshUpdate();
                return;
            }

            var property = label.GetType().GetProperty("text");
            if (property != null && property.CanWrite)
            {
                property.SetValue(label, pieceLabel);
                return;
            }

            if (label is TextMesh textMesh)
                textMesh.text = pieceLabel;
        }

        private void SetLabelCharacters(string pieceLabel)
        {
            for (var i = 0; i < labelCharacters.Length; i++)
            {
                var value = i < pieceLabel.Length ? pieceLabel[i].ToString() : "";
                SetComponentText(labelCharacters[i], value);
            }
        }

        private static void SetComponentText(Component target, string value)
        {
            if (target is TMP_Text tmpText)
            {
                tmpText.text = value;
                tmpText.ForceMeshUpdate();
                return;
            }

            if (target is TextMesh textMesh)
                textMesh.text = value;
        }

        private void SetLabelColor(Color color)
        {
            if (label is TMP_Text tmpText)
            {
                tmpText.color = color;
                tmpText.ForceMeshUpdate();
                return;
            }

            if (label is TextMesh textMesh)
                textMesh.color = color;

            if (labelCharacters == null)
                return;

            foreach (var character in labelCharacters)
            {
                if (character is TMP_Text characterTmpText)
                {
                    characterTmpText.color = color;
                    characterTmpText.ForceMeshUpdate();
                }
                else if (character is TextMesh charMesh)
                {
                    charMesh.color = color;
                }
            }
        }
    }
}
