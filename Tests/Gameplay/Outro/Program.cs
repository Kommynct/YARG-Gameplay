using System;
using YARG.Gameplay;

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
Console.WriteLine("Outro input transitions passed.");

static void Expect(OutroConfirmationResult actual, OutroConfirmationResult expected)
{
    if (actual != expected)
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
