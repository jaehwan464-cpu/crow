using UnityEngine;

namespace CROW.Combat
{
    public enum SparkKind
    {
        Hit = 0,
        Hurt = 1,
        Skill = 2
    }

    [CreateAssetMenu(fileName = "CrowSpriteVfxRegistry", menuName = "CROW/Sprite VFX Registry")]
    public class CrowSpriteVfxRegistry : ScriptableObject
    {
        [Header("Player Health Feathers")]
        public Sprite featherFullSprite;
        public Sprite featherBrokenSprite;

        [Header("Cyborg HUD")]
        public Sprite crosshairNormal;
        public Sprite crosshairLock;
        public Sprite dashLockBracket;
        public Texture2D cyborgBeamTexture;

        [Header("3 Spark Sheets (4 frames each)")]
        public Sprite[] sparkHitFrames;
        public Sprite[] sparkHurtFrames;
        public Sprite[] sparkSkillFrames;

        [Header("Slash & Streak Sheets (4 frames each)")]
        public Sprite[] cyborgSlashStreakFrames;
        public Sprite[] basicSlashFrames;
        public Sprite[] thrustSlashFrames;

        private static CrowSpriteVfxRegistry s_Instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic()
        {
            s_Instance = null;
        }

        public static CrowSpriteVfxRegistry Instance
        {
            get
            {
                if (s_Instance == null)
                {
                    s_Instance = Resources.Load<CrowSpriteVfxRegistry>("CrowSpriteVfxRegistry");
                }
                return s_Instance;
            }
        }

        public Sprite[] GetSparkFrames(SparkKind kind)
        {
            switch (kind)
            {
                case SparkKind.Hurt:
                    return (sparkHurtFrames != null && sparkHurtFrames.Length > 0) ? sparkHurtFrames : sparkHitFrames;
                case SparkKind.Skill:
                    return (sparkSkillFrames != null && sparkSkillFrames.Length > 0) ? sparkSkillFrames : sparkHitFrames;
                case SparkKind.Hit:
                default:
                    return sparkHitFrames;
            }
        }
    }
}
