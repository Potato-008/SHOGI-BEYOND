using UnityEngine;

namespace ShogiBeyond
{
    public sealed class ShogiBoard3DPreview : MonoBehaviour
    {
        [SerializeField] private GameObject boardPrefab;
        [SerializeField] private GameObject fuPrefab;
        [SerializeField] private GameObject kyoshaPrefab;
        [SerializeField] private GameObject keimaPrefab;
        [SerializeField] private GameObject ginshoPrefab;
        [SerializeField] private GameObject kinshoPrefab;
        [SerializeField] private GameObject kakugyoPrefab;
        [SerializeField] private GameObject hishaPrefab;
        [SerializeField] private GameObject oushoPrefab;

        [ContextMenu("Build Standard Setup Preview")]
        public void BuildStandardSetupPreview()
        {
            ClearChildren();
            if (boardPrefab != null)
                Instantiate(boardPrefab, transform);

            SpawnBackRank(true, 4);
            SpawnRookBishop(true, 3);
            SpawnPawns(true, 2);

            SpawnBackRank(false, -4);
            SpawnRookBishop(false, -3);
            SpawnPawns(false, -2);
        }

        private void SpawnBackRank(bool gote, int z)
        {
            var prefabs = new[]
            {
                kyoshaPrefab, keimaPrefab, ginshoPrefab, kinshoPrefab, oushoPrefab, kinshoPrefab, ginshoPrefab, keimaPrefab, kyoshaPrefab
            };

            for (var x = 0; x < 9; x++)
                Spawn(prefabs[x], x - 4, z, !gote);
        }

        private void SpawnRookBishop(bool gote, int z)
        {
            if (gote)
            {
                Spawn(hishaPrefab, -3, z, false);
                Spawn(kakugyoPrefab, 3, z, false);
            }
            else
            {
                Spawn(kakugyoPrefab, -3, z, true);
                Spawn(hishaPrefab, 3, z, true);
            }
        }

        private void SpawnPawns(bool gote, int z)
        {
            for (var x = -4; x <= 4; x++)
                Spawn(fuPrefab, x, z, !gote);
        }

        private void Spawn(GameObject prefab, int x, int z, bool sente)
        {
            if (prefab == null)
                return;

            var instance = Instantiate(prefab, transform);
            instance.transform.localPosition = new Vector3(x, 0.08f, z);
            instance.transform.localRotation = Quaternion.Euler(0f, sente ? 0f : 180f, 0f);
            var piece = instance.GetComponent<ShogiPiece3D>();
            if (piece != null)
                piece.Setup(null, sente);
        }

        private void ClearChildren()
        {
            for (var i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying)
                    Destroy(transform.GetChild(i).gameObject);
                else
                    DestroyImmediate(transform.GetChild(i).gameObject);
            }
        }
    }
}
