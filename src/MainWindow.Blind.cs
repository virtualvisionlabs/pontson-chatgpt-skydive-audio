// The blind test page of the window: seal a secret, play it, reveal it.
// Skydive reads the screen: nothing here may hint at the secret, or at the expected answer, before the reveal.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace PontSon
{
    partial class MainWindow
    {
        const string Gap = "\r\n\r\n";

        Panel blind;
        Label blindState, blindHow;
        TextBox blindBox;
        Button blindPlay, blindReveal;

        Secret secret;
        bool secretWithPontSon, played;
        string revealed;

        void BuildBlind()
        {
            blind = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Back, Visible = false };
            Controls.Add(blind);
            PutText(blind, T("Blind test: the sealed secret", "Essai à l'aveugle : le secret scellé"), 16, 12, 448, 34, 16, Theme.Ink);
            blindState = PutText(blind, "", 18, 48, 446, 24, 10, Theme.Soft, FontStyle.Bold);
            blindHow = PutText(blind, "", 18, 80, 446, 214, 10, Theme.Ink);
            var box = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                BackColor = Theme.Card,
                ForeColor = Theme.Ink,
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 10.5f)
            };
            blindBox = Put(blind, box, 18, 300, 444, 186);
            blindPlay = PutButton(blind, T("Play the secret", "Jouer le secret"), 16, 504, 170, 46, true, PlaySecret);
            blindReveal = PutButton(blind, T("Reveal", "Dévoiler"), 198, 504, 126, 46, false, RevealSecret);
            PutButton(blind, T("Back", "Retour"), 336, 504, 128, 46, false, () =>
            {
                blind.Visible = false;
                main.Visible = true;
            });
        }

        /// <summary>The sealed line says whether PontSon was on. If that changed since, the secret is no longer valid.</summary>
        bool Outdated { get { return secretWithPontSon != engine.Flowing; } }

        void ShowBlind()
        {
            NewSecret();
            main.Visible = false;
            blind.Visible = true;
            ShowSecret();
        }

        void NewSecret()
        {
            if (secret != null) secret.Dispose();
            Cursor = Cursors.WaitCursor;
            try { secret = new Secret(Program.French, engine.Flowing); }
            finally { Cursor = Cursors.Default; }
            secretWithPontSon = engine.Flowing;
            played = false;
        }

        void PlaySecret()
        {
            if (secret == null || secret.Revealed || Outdated) NewSecret();
            else
            {
                played = true;
                secret.Play(Hidden ? 0.001f : 0.5f); // practically inaudible during the automatic tests
            }
            ShowSecret();
        }

        void RevealSecret()
        {
            if (secret == null || secret.Playing || !played) return;
            revealed = secret.Reveal();
            ShowSecret();
        }

        void ShowSecret()
        {
            // Once revealed, the answer takes the place of the instructions.
            bool open = secret.Revealed;
            blindHow.Visible = !open;
            blindBox.SetBounds(Scaled(18), Scaled(open ? 88 : 300), Scaled(444), Scaled(open ? 398 : 186));

            blindState.ForeColor = secretWithPontSon ? Theme.Green : Theme.Yellow;
            Say(blindState, secretWithPontSon
                ? T("PontSon is ON.", "PontSon est ALLUMÉ.")
                : T("PontSon is OFF.", "PontSon est ARRÊTÉ."));
            Say(blindHow, Instructions());
            Say(blindBox, "SHA-256\r\n" + secret.Fingerprint + Gap + (open ? Answer() : Progress()));

            Say(blindPlay, open || Outdated ? T("New secret", "Nouveau secret")
                : played ? T("Play it again", "Rejouer")
                : T("Play the secret", "Jouer le secret"));
            blindPlay.Enabled = !secret.Playing;
            blindReveal.Enabled = played && !secret.Playing && !open;
        }

        string Instructions()
        {
            string text = T(
                "1. PontSon has drawn words, beeps and instruments at random. " +
                "The fingerprint below seals them: they cannot be changed any more." + Gap +
                "2. Play it, then ask Skydive: " +
                "\"Which words, how many beeps, and which instruments did you hear, in order?\"" + Gap +
                "3. Reveal, and compare.",
                "1. PontSon a tiré au hasard des mots, des bips et des instruments. " +
                "L'empreinte plus bas les scelle : on ne peut plus les changer." + Gap +
                "2. Joue-le, puis demande à Skydive : " +
                "« Quels mots, combien de bips et quels instruments as-tu entendus, dans l'ordre? »" + Gap +
                "3. Dévoile, et compare.");
            if (secretWithPontSon) return text;
            return text + Gap + T(
                "Use headphones, or cut your microphone: on loudspeakers, Skydive hears the room, and the test proves nothing.",
                "Mets des écouteurs, ou coupe ton micro : sur haut-parleurs, Skydive entend la pièce, et l'essai ne prouve rien.");
        }

        string Progress()
        {
            string text;
            if (secret.Failed)
                text = T("It could not be played: check your speakers.", "Impossible de le jouer : vérifie tes haut-parleurs.");
            else if (secret.Playing)
                text = T("Playing...", "Ça joue...");
            else if (played)
                text = T("Played. Still sealed.", "Joué. Toujours scellé.");
            else
                text = T("Sealed.", "Scellé.");
            if (Program.French && secret.WordsInEnglish)
                text += "\r\nLes mots sont en anglais : ce PC n'a pas de voix française.";
            return text;
        }

        string Answer()
        {
            return T("Words        ", "Mots         ") + secret.Words + "\r\n"
                + T("Beeps        ", "Bips         ") + secret.Beeps + "\r\n"
                + "Instruments  " + secret.Played + Gap
                + T("The sealed line, whose SHA-256 is above:", "La ligne scellée, celle du SHA-256 plus haut :") + "\r\n"
                + revealed;
        }

        string CommandBlindTest()
        {
            ShowBlind();
            PlaySecret();
            return "{\"sha256\": \"" + secret.Fingerprint + "\", \"pontson_on\": " + Json(secretWithPontSon)
                + ", \"seconds\": " + (int)Math.Ceiling(secret.Seconds) + "}";
        }

        string CommandReveal()
        {
            if (secret == null || !played) return "ERROR no secret has been played";
            if (secret.Playing) return "ERROR still playing";
            if (!secret.Revealed) RevealSecret();
            return revealed;
        }
    }
}
