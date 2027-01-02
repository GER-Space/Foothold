namespace Foothold
{
    /// <summary>
    /// Where a building has an airlock ("airlock = q,r,direction" in its definition, for heading 0): one of its cells and
    /// the direction (index into HexCoord's directions) of the edge it opens to
    /// </summary>
    public struct AirlockPlace
    {
        public readonly HexCoord cell;
        public readonly int direction;

        public AirlockPlace(HexCoord cell, int direction)
        {
            this.cell = cell;
            this.direction = direction;
        }

        /// <summary>The cell it is in when the building stands at center with this heading, and the direction it faces</summary>
        public HexCoord At(HexCoord center, float heading, out int facing)
        {
            int steps = ((int)System.Math.Round(heading / 60f) % 6 + 6) % 6;
            facing = (direction + steps) % 6;
            return center + cell.Turned(steps);
        }

        public static bool TryParse(string text, out AirlockPlace place)
        {
            place = new AirlockPlace();
            string[] parts = (text ?? "").Split(',');
            if (parts.Length != 3 || !int.TryParse(parts[0].Trim(), out int q) || !int.TryParse(parts[1].Trim(), out int r) ||
                !int.TryParse(parts[2].Trim(), out int direction) || direction < 0 || direction > 5)
            {
                return false;
            }
            place = new AirlockPlace(new HexCoord(q, r), direction);
            return true;
        }
    }
}
