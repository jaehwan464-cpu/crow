using System.Collections.Generic;
using UnityEngine;

namespace CROW.Combat
{
    /// <summary>
    /// WaitForSeconds 인스턴스를 재사용하여 코루틴 실행 시 GC 메모리 할당(Alloc)을 0으로 만듭니다.
    /// </summary>
    public static class WaitCache
    {
        private static readonly Dictionary<float, WaitForSeconds> s_WaitSecondsMap = new Dictionary<float, WaitForSeconds>(16);

        public static WaitForSeconds ForSeconds(float seconds)
        {
            if (seconds <= 0.0001f) seconds = 0.0001f;
            if (!s_WaitSecondsMap.TryGetValue(seconds, out var wait))
            {
                wait = new WaitForSeconds(seconds);
                s_WaitSecondsMap[seconds] = wait;
            }
            return wait;
        }
    }
}
