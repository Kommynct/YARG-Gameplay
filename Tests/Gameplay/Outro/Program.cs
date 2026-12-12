using System;
using YARG.Gameplay;
using YARG.Audio.BASS;

var confirmation = new OutroConfirmation<string>();
Expect(confirmation.SetButton("guitar", true, false), OutroConfirmationResult.None);
Expect(confirmation.SetButton("guitar", true, true), OutroConfirmationResult.None);
Expect(confirmation.SetButton("guitar", false, true), OutroConfirmationResult.None);
Expect(confirmation.SetButton("guitar", true, true), OutroConfirmationResult.Requested);
Expect(confirmation.SetButton("guitar", true, true), OutroConfirmationResult.None);
Expect(confirmation.SetButton("guitar", false, true), OutroConfirmationResult.None);
Expect(confirmation.SetButton("bass", true, true), OutroConfirmationResult.Requested);
Expect(confirmation.SetButton("bass", false, true), OutroConfirmationResult.None);
Expect(confirmation.SetButton("bass", true, true), OutroConfirmationResult.Confirmed);
Expect(new OutroConfirmation<string>().SetButton("bass", true, true), OutroConfirmationResult.Requested);
// Completion is gated by every active player's resolved performance, both
// source clocks and selected video state. Calibration and speed cannot move
// the real heard audio past the silent boundary.
Check(IntroSilence.CanSkipOutro(true, false, 100, 130, 101, 101, 1));
Check(!IntroSilence.CanSkipOutro(false, false, 100, 130, 120, 120, 1));
Check(!IntroSilence.CanSkipOutro(true, true, 100, 130, 120, 120, 1));
Check(!IntroSilence.CanSkipOutro(true, false, 100, 130, 99, 120, 1));
Check(!IntroSilence.CanSkipOutro(true, false, 100, 130, 120, 99, 1));
Check(!IntroSilence.CanSkipOutro(true, false, double.NaN, 130, 120, 120, 1));
Check(!IntroSilence.CanSkipOutro(true, false, 130, 130, 130, 130, 1));
Check(!IntroSilence.CanSkipOutro(true, false, 100, 130, 100.15, 100.15, 2));
Check(IntroSilence.CanSkipOutro(true, false, 100, 130, 100.3, 100.3, 2));
Console.WriteLine("Outro input transitions and silent outro eligibility passed.");

static void Check(bool condition)
{
    if (!condition) throw new InvalidOperationException("Unexpected silent outro eligibility.");
}

static void Expect(OutroConfirmationResult actual, OutroConfirmationResult expected)
{
    if (actual != expected)
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
