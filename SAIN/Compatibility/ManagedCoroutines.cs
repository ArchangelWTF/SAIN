#if SPT5_IL2CPP
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using UnityEngine;

namespace SAIN.Compatibility;

internal static class ManagedCoroutines
{
    internal static Coroutine StartCoroutine(this MonoBehaviour owner, IEnumerator coroutine)
    {
        return owner.StartCoroutine(coroutine.WrapToIl2Cpp());
    }
}
#endif
