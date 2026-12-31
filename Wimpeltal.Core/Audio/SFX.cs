using System.Collections.Generic;

namespace Wimpeltal.Audio
{
    public static class SFX
    {
        public static short[] ConvertToWav(Data.Buffer data, int level = 0, bool invert = false, bool signed = false)
        {
            List<short> wavData = new List<short>();

            while (data.Readable())
            {
                byte sample = data.Pop<byte>();
                if (signed)
                {
                    wavData.Add((short)(unchecked((sbyte)sample) * 256));
                    continue;
                }

                int value = sample;

                value += level;

                if (invert)
                {
                    value = 0xFF - value;
                }

                value *= 0xFF;

                wavData.Add((short)value);
            }

            return wavData.ToArray();
        }
    }
}
