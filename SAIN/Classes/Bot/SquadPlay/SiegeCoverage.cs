#nullable enable
using System;

namespace SAIN.SAINComponent.Classes.SquadPlay;

internal static class SiegeCoverage
{
    // Rows are distinct map exits. Columns are available SAIN squad members.
    // Reassign an earlier match when its member is the only option for a later exit.
    internal static int[]? Assign(bool[,] visible, Func<int,bool>? tolerate = null)
    {
        int exits = visible.GetLength(0),
            members = visible.GetLength(1);
        if (exits < 2 || members < 2 || tolerate == null && exits > members)
            return null;
        var memberExit = new int[members];
        Array.Fill(memberExit, -1);
        bool Match(int exit, bool[] visited)
        {
            for (int member = 0; member < members; member++)
            {
                if (visited[member] || !visible[exit, member])
                    continue;
                visited[member] = true;
                if (memberExit[member] >= 0 && !Match(memberExit[member], visited))
                    continue;
                memberExit[member] = exit;
                return true;
            }
            return false;
        }
        int covered = 0;
        for (int exit = 0; exit < exits; exit++)
            if (Match(exit, new bool[members])) covered++;
        if (covered < 2 || covered * 2 < exits) return null;
        var watchers = new int[exits];
        Array.Fill(watchers,-1);
        for (int member = 0; member < members; member++)
            if (memberExit[member] >= 0)
                watchers[memberExit[member]] = member;
        for (int exit = 0; exit < exits; exit++)
            if (watchers[exit] < 0 && tolerate?.Invoke(exit) != true) return null;
        return watchers;
    }
}
