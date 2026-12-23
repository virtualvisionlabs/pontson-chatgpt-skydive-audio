// What to tell people about each problem: what is wrong, then what to do.
namespace PontSon
{
    static class Advice
    {
        /// <summary>Said before the start and at the stop: PontSon does not choose a microphone in somebody's place.</summary>
        public static string CableIsMicrophone
        {
            get
            {
                return Program.T(
                    "Windows already uses the cable as your microphone, so other programs do not hear you. " +
                    "Choose your own in Sound settings: PontSon then gives that one back.",
                    "Windows se sert déjà du câble comme micro : les autres programmes ne t'entendent pas. " +
                    "Choisis le tien dans les réglages du son : c'est lui que PontSon te remettra.");
            }
        }

        public static string For(Problem problem)
        {
            switch (problem)
            {
                case Problem.NoCable:
                    return Program.T(
                        "VB-Cable is missing. Install it (free, from its official site), restart the PC, then come back.",
                        "VB-Cable manque. Installe-le (gratuit, sur son site officiel), redémarre le PC, puis reviens.");
                case Problem.OldWindows:
                    return Program.T(
                        "This Windows is too old: PontSon needs Windows 10 version 2004 or later.",
                        "Ce Windows est trop vieux : il faut Windows 10 version 2004 ou plus récent.");
                case Problem.OutputIsCable:
                    return Program.T(
                        "Windows is playing its sound into the cable, so you hear nothing. " +
                        "Choose your speakers in the taskbar's volume menu: PontSon will continue by itself.",
                        "Windows joue le son dans le câble : tu n'entends rien. " +
                        "Choisis tes haut-parleurs dans le menu du volume, en bas à droite : PontSon repartira tout seul.");
                case Problem.CableInSpeakers:
                    return Program.T(
                        "Windows plays CABLE Output in your speakers (\"Listen to this device\"), which makes an endless echo. " +
                        "Turn that option off: PontSon will continue by itself.",
                        "Windows joue CABLE Output dans tes haut-parleurs " +
                        "(« Écouter ce périphérique ») : ça ferait un écho sans fin. " +
                        "Enlève cette option : PontSon repartira tout seul.");
                case Problem.CableBusy:
                    return Program.T(
                        "Another program is using CABLE Input. Close it: PontSon will continue by itself.",
                        "Un autre programme se sert de CABLE Input. Ferme-le : PontSon repartira tout seul.");
                case Problem.ExclusiveOff:
                    return Program.T(
                        "Windows forbids exclusive use of CABLE Input. Allow it in Sound settings > CABLE Input > Advanced. " +
                        "Without it, Skydive would hear itself.",
                        "Windows interdit le mode exclusif sur CABLE Input. Permets-le dans Son > CABLE Input > Avancé. " +
                        "Sans lui, Skydive s'entendrait lui-même.");
                case Problem.CableError:
                    return Program.T(
                        "The cable does not answer. PontSon keeps trying. If you have just installed VB-Cable, restart the PC.",
                        "Le câble ne répond pas. PontSon continue d'essayer. Si tu viens d'installer VB-Cable, redémarre le PC.");
                case Problem.PcSoundLost:
                    return Program.T(
                        "The PC sound is not being recorded. PontSon keeps trying.",
                        "Le son du PC n'est plus capté. PontSon continue d'essayer.");
                case Problem.MicrophoneBlocked:
                    return Program.T(
                        "Windows blocks microphones for desktop apps, so Skydive hears nothing. " +
                        "Allow them in Settings > Privacy > Microphone.",
                        "Windows bloque les micros pour les applis de bureau : Skydive n'entend rien. " +
                        "Permets-les dans Paramètres > Confidentialité > Microphone.");
                case Problem.NotComingOut:
                    return Program.T(
                        "The sound goes into the cable but does not come out. " +
                        "Check that CABLE Output is not muted in Sound settings.",
                        "Le son entre dans le câble mais n'en sort pas. " +
                        "Vérifie que CABLE Output n'est pas en sourdine dans les réglages du son.");
                case Problem.MicrophoneChanged:
                    return Program.T(
                        "Another program keeps changing the Windows microphone: Skydive may be hearing the room instead of the PC. " +
                        "Close that program, or stop PontSon.",
                        "Un autre programme change sans arrêt le micro de Windows : Skydive entend peut-être la pièce au lieu du PC. " +
                        "Ferme ce programme, ou arrête PontSon.");
                case Problem.DirectMicrophone:
                    return Program.T(
                        "ChatGPT is listening to your REAL microphone directly: your voice is going out. " +
                        "End the Skydive conversation and start it again.",
                        "ChatGPT écoute directement ton VRAI micro : ta voix part. " +
                        "Termine la conversation avec Skydive et recommence-la.");
                case Problem.MicrophoneInSpeakers:
                    return Program.T(
                        "Windows plays your microphone in the speakers (\"Listen to this device\"), " +
                        "so your voice is in the PC sound. Turn that option off.",
                        "Windows joue ton micro dans les haut-parleurs (« Écouter ce périphérique ») : " +
                        "ta voix est dans le son du PC. Enlève cette option.");
                default:
                    return Program.T(
                        "No microphone found for your voice. Plug one in, or choose \"No\": Skydive still hears the PC.",
                        "Aucun micro trouvé pour ta voix. Branches-en un, ou choisis « Non » : Skydive entend quand même le PC.");
            }
        }
    }
}
