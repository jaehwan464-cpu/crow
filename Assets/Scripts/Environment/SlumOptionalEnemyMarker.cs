using UnityEngine;

namespace CROW.Environment
{
    public interface ISlumSectorResettable
    {
        int OwnerSectorIndex { get; }
        void ResetForSectorRetry(bool hasEnteredLowerZone);
    }

    public class SlumOptionalEnemyMarker : MonoBehaviour
    {
        public int parentSectorIndex = 0;
        public bool isLowerPitEnemy = false;
        [System.NonSerialized] public bool hasBecomeRequired = false;

        public bool IsCurrentlyRequired => isLowerPitEnemy && hasBecomeRequired;
    }
}
