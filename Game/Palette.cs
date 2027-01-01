using Godot;

namespace SpaceGame;

public static class Palette
{
    public static readonly Color You = new("4db4ff");
    public static readonly Color Enemy = new("ff7a3c");
    public static readonly Color Text = new("dce8f5");
    public static readonly Color Dim = new("8fa3ba");
    public static readonly Color Panel = new(0.035f, 0.06f, 0.105f, 0.88f);
    public static readonly Color Edge = new(0.3f, 0.48f, 0.68f, 0.35f);
    public static readonly Color Good = new("7ddc8c");
    public static readonly Color Warn = new("ffc857");
    public static readonly Color Shield = new("9fd8ff");
    public static readonly Color Lane = new("7f9fd0");
    public static readonly Color Plasma = new("8dff8a");
    public static Color Team(int owner) => owner == 0 ? You : Enemy;
}
