namespace ComponentMini;

public sealed class HomePage
{
    public int Apples { get; set; } = 3;
    public string Picked { get; set; } = "none";
    public string Summary => "Apples " + Apples + " · Picked " + Picked + " · Total " + ComputeTotal();

    public void Increment()
    {
        Apples = Apples + 1;
    }

    public void OnPick(string label)
    {
        Picked = label;
    }

    public void OnChip(string label)
    {
        Picked = "chip:" + label;
    }

    int ComputeTotal() => Apples + 5;
}
