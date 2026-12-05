using SAIN.SAINComponent.Classes.SquadPlay;

int cases = 0;
for (int exits = 0; exits <= 3; exits++)
{
    for (int members = 0; members <= 4; members++)
    {
        for (int mask = 0; mask < (1 << (exits * members)); mask++)
        {
            var visible = new bool[exits, members];
            for (int i = 0; i < exits; i++)
                for (int j = 0; j < members; j++)
                    visible[i,j] = (mask & (1 << (i * members + j))) != 0;
            var actual = SiegeCoverage.Assign(visible);
            bool Possible(int exit, int used)
            {
                if (exit == exits) return true;
                for (int j = 0; j < members; j++)
                    if ((used & (1 << j)) == 0 && visible[exit,j] && Possible(exit + 1,used | (1 << j)))
                        return true;
                return false;
            }
            bool expected = exits >= 2 && Possible(0,0);
            if (expected != (actual != null) || (actual != null && (actual.Length != exits ||
                actual.Distinct().Count() != exits || actual.Where((j,i) => !visible[i,j]).Any())))
                throw new Exception($"Invalid assignment for {exits} exits, {members} members, mask {mask}.");
            cases++;
        }
    }
}
Console.WriteLine($"{cases} exit assignment layouts checked.");
