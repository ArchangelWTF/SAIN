#if SPT5_IL2CPP
using System;
using UnityEngine;

namespace SAIN;

internal sealed class SainLifecycle(IntPtr pointer) : MonoBehaviour(pointer)
{
    internal SAINPlugin Plugin;

    private void Start() => Plugin?.Start();
    private void Update() => Plugin?.Update();
    private void LateUpdate() => Plugin?.LateUpdate();
    private void OnGUI() => Plugin?.OnGUI();
    private void OnDestroy() => Plugin?.OnDestroy();
}
#endif
