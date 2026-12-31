using System;
using System.IO;

namespace Wimpeltal;

internal partial class Player
{
    internal PersonaState Persona { get; } = new();
}

// Positions include tile zero. A zero event time, not a zero position, means
// no grudge. The recipient's letter history is shared even if the local inbox
// was emptied, muted or skipped during replay.
internal sealed class PersonaState
{
    internal uint LostPost, LostAt, PreviousPost, PreviousAt, BorderPost, BorderAt;
    internal uint LastLetter, LetterCount, LetterVariants;
    // 0 = not sent, otherwise 1..20 encode both face and wording.
    internal uint Greeting, Outpost;

    // One wire order for save files, online worlds and checksums.
    internal void Write(Action<uint> put)
    {
        put(LostPost); put(LostAt);
        put(PreviousPost); put(PreviousAt);
        put(BorderPost); put(BorderAt);
        put(LastLetter); put(LetterCount); put(LetterVariants);
        put(Greeting); put(Outpost);
    }

    internal void Read(Func<uint> next, uint tileCount, uint now)
    {
        LostPost = next(); LostAt = next();
        PreviousPost = next(); PreviousAt = next();
        BorderPost = next(); BorderAt = next();
        LastLetter = next(); LetterCount = next(); LetterVariants = next();
        Greeting = next(); Outpost = next();
        if (LostPost >= tileCount || PreviousPost >= tileCount || BorderPost >= tileCount ||
            LostAt > now || PreviousAt > now || BorderAt > now || LastLetter > now ||
            LetterCount > RivalLetters.Limit || LetterVariants >= 1u << 22 ||
            Greeting > 22 || Outpost > 22 || (Outpost != 0 && Greeting == 0) ||
            System.Numerics.BitOperations.PopCount(LetterVariants) +
                (Greeting == 0 ? 0 : 1) + (Outpost == 0 ? 0 : 1) != LetterCount)
            throw new InvalidDataException("Invalid rival history.");
    }

    internal void Read(SaveReaderTextValue row, uint tileCount, uint now)
    {
        // Original format-8 reference predates the two settlement letters.
        if (row.Count is not (9 or 11)) throw new InvalidDataException("Incomplete rival history.");
        int i = 0;
        try { Read(() => i < row.Count ? row[i++].ReadUInt() : 0u, tileCount, now); }
        catch (Exception e) when (e is OverflowException or FormatException)
        {
            throw new InvalidDataException("Invalid rival history.", e);
        }
    }

    internal void Save(SaveWriterText writer)
    {
        if ((LostPost | LostAt | PreviousPost | PreviousAt | BorderPost | BorderAt |
            LastLetter | LetterCount | LetterVariants) != 0)
            Write(writer.Value("persona").Write);
    }
}
