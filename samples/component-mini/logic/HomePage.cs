using System.Threading.Tasks;

namespace ComponentMini;

// Component event lambdas (() => OnPick('stat')) lower to generated wrapper methods on this
// partial class, so the class must be declared partial.
public partial class HomePage
{
    public int Apples { get; set; } = 3;
    public string Picked { get; set; } = "none";
    public int Refreshes { get; private set; }
    public string Summary => "Apples " + Apples + " · Picked " + Picked + " · Refreshes " + Refreshes + " · Total " + ComputeTotal();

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

    public async Task RefreshAsync()
    {
        await Task.Delay(10);
        Refreshes = Refreshes + 1;
    }

    int ComputeTotal() => Apples + 5;
}
