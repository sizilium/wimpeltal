namespace Wimpeltal.Audio
{
    public interface IAudioInterface
    {
        IAudioFactory AudioFactory { get; }

        Data.DataSource DataSource { get; }
    }
}
