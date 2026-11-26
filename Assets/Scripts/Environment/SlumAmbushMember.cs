using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;

namespace CROW.Environment
{
    /// <summary>
    /// 각 구역(Sector)의 1/3 매복 웨이브 적을 식별하는 마커 컴포넌트.
    /// 구역 진입 시 비활성 대기하다가 선배치(2/3) 적의 절반 이상 처치 또는 구역 중앙 돌파 시 출현합니다.
    /// </summary>
    public class SlumAmbushMember : MonoBehaviour
    {
        public int sectorIndex;
    }
}
