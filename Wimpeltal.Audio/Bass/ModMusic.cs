namespace Wimpeltal.Audio.Bass
{
    internal class ModMusic : Music
    {
        internal ModMusic(byte[] data, bool useAmigaTiming)
            : base(BassLib.LoadModMusic(data, useAmigaTiming))
        {

        }

        protected override void FreeMusic(int channel)
        {
            BassLib.FreeModMusic(channel);
        }
    }
}
