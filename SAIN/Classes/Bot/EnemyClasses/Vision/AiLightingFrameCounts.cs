using System;

namespace SAIN.SAINComponent.Classes.EnemyClasses;

internal sealed class AiLightingFrameCounts
{
    private int _lastFrame = -1;
    private int _samplesThisFrame;

    internal int MaxSamplesPerFrame { get; private set; }
    internal int FramesOverBudget { get; private set; }

    internal void Record(int frame)
    {
        if (frame != _lastFrame)
        {
            _lastFrame = frame;
            _samplesThisFrame = 0;
        }

        _samplesThisFrame++;
        MaxSamplesPerFrame = Math.Max(MaxSamplesPerFrame, _samplesThisFrame);
        if (_samplesThisFrame == 2)
        {
            FramesOverBudget++;
        }
    }
}
