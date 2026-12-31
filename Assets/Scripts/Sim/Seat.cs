namespace DH.Sim
{
    /// <summary>
    /// The person playing. Sends their controller to one player and handles switching on defense:
    /// tap to control the nearest teammate, hold to trade matchups with them.
    /// Control goes back to their own player at every check ball.
    /// </summary>
    public sealed class Seat
    {
        const float Hold = 0.3f;
        public readonly int Home;
        public int Current { get; private set; }
        bool passWas;
        float held = -1;

        public Seat(int home) { Home = Current = home; }

        public void Apply(GameSim g, PlayerInput input)
        {
            if (g.Phase != Phase.Live) { Current = Home; held = -1; }
            Player p = g.Players[Current];
            bool defending = g.Phase == Phase.Live && g.Possession != p.Team && g.Ball.State == BallState.Held;
            if (!defending) held = -1;
            else if (input.Pass && !passWas) held = 0;
            else if (held >= 0 && input.Pass)
            {
                held += GameSim.Dt;
                if (held >= Hold) { held = -1; g.PendingSwap = p; }
            }
            else if (held >= 0) { held = -1; Current = g.Mate(p)?.Id ?? Current; }
            passWas = input.Pass;
            for (int i = 0; i < g.Human.Length; i++) g.Human[i] = i == Current ? input : (PlayerInput?)null;
        }
    }
}
