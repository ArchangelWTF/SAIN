using System.IO;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace SAIN.Burst
{
    public enum EBurstLoadResult
    {
        Compiled,
        LibraryMissing,
        LibraryRejected,
        RunningManaged,
    }

    public static class BurstBootstrap
    {
        public const string NATIVE_LIBRARY_NAME = "SAIN.Burst_win_x86_64.dll";

        /// <summary>
        /// Loads the AOT library built alongside this assembly. Must run before any SAIN.Burst job is scheduled.
        /// </summary>
        public static EBurstLoadResult Load(string directory)
        {
            string path = Path.Combine(directory, NATIVE_LIBRARY_NAME);
            if (!File.Exists(path))
            {
                return EBurstLoadResult.LibraryMissing;
            }

            if (!BurstRuntime.LoadAdditionalLibrary(path))
            {
                return EBurstLoadResult.LibraryRejected;
            }

            return IsBurstCompiled() ? EBurstLoadResult.Compiled : EBurstLoadResult.RunningManaged;
        }

        public static bool IsBurstCompiled()
        {
            var result = new NativeArray<int>(1, Allocator.TempJob);
            new BurstProbeJob { Result = result }.Run();
            bool compiled = result[0] == 1;
            result.Dispose();
            return compiled;
        }

        [BurstCompile]
        private struct BurstProbeJob : IJob
        {
            public NativeArray<int> Result;

            public void Execute()
            {
                Result[0] = 1;
                MarkManaged();
            }

            [BurstDiscard]
            private void MarkManaged()
            {
                Result[0] = 0;
            }
        }
    }
}
