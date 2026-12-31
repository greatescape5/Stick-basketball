namespace DH.Sim
{
    /// <summary>
    /// The person playing. Sends their controller to one player and handles switching on defense.
    /// Control goes back to their own player at every check ball.
    /// </summary>
    public sealed class Seat
    {
        public readonly int Home;
        public int Current { get; private set; }
        bool passWas;

        public Seat(int home) { Home = Current = home; }

        public void Apply(GameSim g, PlayerInput input)
        {
            if (g.Phase != Phase.Live) Current = Home;
            Player p = g.Players[Current];
            bool defending = g.Phase == Phase.Live && g.Possession != p.Team && g.Ball.State == BallState.Held;
            if (defending && input.Pass && !passWas) Current = g.Mate(p)?.Id ?? Current;
            passWas = input.Pass;
            for (int i = 0; i < g.Human.Length; i++) g.Human[i] = i == Current ? input : (PlayerInput?)null;
        }
    }
}
