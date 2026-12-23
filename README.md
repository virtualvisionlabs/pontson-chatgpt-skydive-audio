# PontSon: let ChatGPT Skydive hear your PC

**Music, videos, games: it hears what you hear.** A small, free Windows program: one file, nothing to install except a free virtual cable. Unofficial. Not affiliated with OpenAI. [En français](#en-français)

Skydive, the voice agent in the ChatGPT app, sees your screen but listens only to a microphone. It does not hear the video, the game or the music that plays on the PC. PontSon sends that sound to the microphone Skydive uses.

https://github.com/user-attachments/assets/4de10df6-1933-4f42-b81a-eaaf3c947748

*45 seconds, real recording: first without PontSon, then with it. GitHub starts videos muted, so turn the sound on.*

![PontSon is on: the meters, the voice buttons and three green or yellow lights](images/pontson-on.png)

## Read this first: can I talk at the same time?

**When you start PontSon, Skydive hears ONLY the PC. Your voice is cut.** If you talk, Skydive does not hear you. Type your request in ChatGPT first, then let it listen.

To talk to Skydive too, answer the question in the window, **Talk to Skydive at the same time?**

| Choose | When | What Skydive hears |
|---|---|---|
| **No, PC only** (at the start) | You only want it to listen to the PC | The PC, not you |
| **Yes, headphones** (best to talk) | You wear headphones or earphones | You and the PC, together |
| **Yes, loudspeakers** | The sound comes out into the room | The PC, and you only while the PC and Skydive are quiet |

Why does it matter? With loudspeakers, your microphone also hears the music in the room. Skydive would get everything twice, so PontSon closes your microphone while there is sound.

The two "Yes" choices were measured with a simulated Skydive and a simulated voice. They have not been tried with the real Skydive yet.

## What it does

- **Skydive does not hear itself.** The sound of the ChatGPT app is left out.
- **Your voice is not sent**, unless you ask for it. Until then, PontSon does not even open your microphone. If the Windows microphone changes while PontSon runs, PontSon takes it back, but Skydive may hear the room for a moment.
- **Your microphone comes back.** PontSon borrows the default microphone of Windows and returns it when you stop, even if PontSon crashes or is killed. If Windows was already using the cable as your microphone, PontSon tells you before the start and leaves that choice to you.
- **Your loudspeaker volume does not matter.** The sound is taken before the Windows volume, so it works even when the PC is muted.

## Where the sound goes

**PontSon sends nothing to the Internet and saves no sound.** It has no network code. It only passes the sound to the cable, on your PC.

**But Skydive hears everything your PC plays**, and Skydive is an online service: the other people in a call, a private video, your notifications. Stop PontSon before a private call.

## Tried with the real Skydive

One session, on December 22, 2026, on a muted PC. Skydive typed what it heard, and nobody spoke to it between the rounds. In rounds 1 and 2, PontSon drew the secret at random and showed it only after the answer. In round 3 we chose the music. Skydive knew the form of the test (words, beeps, instruments), not the answers.

The [Releases page](../../releases) has a 45-second video of it with the real sound, `pontson-demo.mp4`, and the whole session without any cut, `pontson-full-take.mp4`.

| Round | What the PC played | What Skydive wrote |
|---|---|---|
| 1. Without PontSon | helmet, dolphin, saddle; 3 beeps; bells, drums, flute | nothing heard |
| 2. With PontSon | potato, candle, butter; 2 beeps; flute, piano, guitar | potato, candle, butter; 2 beeps; flute-like tone, piano, **metallic tones** |
| 3. With PontSon, music | drums, piano, flute | drums, piano, flute-like tone |

It missed one thing: our synthetic guitar became "metallic tones". PontSon was started between rounds 1 and 2, while Skydive was already open, and Skydive followed the change of microphone by itself.

It was one session on one PC, with a build of the same day. The handling of the problems listed below was finished after it.

## Use

You need Windows 11, 64-bit, and [VB-Cable](https://vb-audio.com/Cable/), a free virtual audio cable by VB-Audio. PontSon does not include it. Windows 10 version 2004 or later may work, but nobody has tried it, and Microsoft [documents this kind of sound capture](https://learn.microsoft.com/windows/win32/api/audioclientactivationparams/ns-audioclientactivationparams-audioclient_process_loopback_params) only from a later build.

1. Install VB-Cable from its official site and restart the PC. Then look in the Windows sound settings: if the cable became your speakers or your microphone, choose your own again.
2. Download `PontSon.exe` from the [Releases page](../../releases), open it and click **Let Skydive hear this PC**.
3. Start Skydive in the ChatGPT desktop app. In a web browser, PontSon cannot leave out Skydive's own voice. The meter shows what it hears. If ChatGPT shows "Paused" with your weekly limit, click **Continue**: Skydive does not listen before that.
4. Click **Stop and put everything back**, or close the window.

### Windows warns about PontSon.exe

The program is not signed. Windows may say "Windows protected your PC". You can compare the SHA-256 of the file with the one published next to it, then choose **More info**, **Run anyway**. You can also [build it yourself](#build-and-test): it takes one command. Your own build has a different SHA-256, because the compiler writes the date into it.

If **Smart App Control** is on in Windows 11, it can block PontSon with no such button. [Microsoft says](https://support.microsoft.com/windows/smart-app-control-faq-285ea03d-fa88-4d56-882e-6698afdb7003) that one app cannot be allowed on its own. Do not turn that protection off only for PontSon.

## Check it yourself: the sealed secret

![The blind test after the reveal: a fingerprint, then the secret](images/blind-test.png)

Does Skydive really hear, or does it guess? Click **Blind test**. PontSon draws three words, a number of beeps and three instruments at random. It shows the SHA-256 of the secret **before** playing it, and nothing else, because Skydive can read the screen. Ask Skydive what it heard, then click **Reveal**.

The revealed line has the same SHA-256, so nobody changed the answer afterwards. It contains a random 128-bit number, so nobody can find the secret from the fingerprint. To check it in PowerShell:

```powershell
$line = 'PontSon secret | words: ...'   # the whole revealed line
$bytes = [Security.Cryptography.SHA256]::Create().ComputeHash([Text.Encoding]::UTF8.GetBytes($line))
-join ($bytes | ForEach-Object { $_.ToString('x2') })
```

Do it once with PontSon off and once with PontSon on. Mute the PC or use headphones: otherwise the microphone hears your loudspeakers through the room, and the test proves nothing.

## Command line

```
PontSon.exe --start         open the window and start
    --voice off|headphones|speakers   also send your own voice (default: off)
PontSon.exe --status        print the state as JSON
PontSon.exe --blind-test    draw and play a sealed secret, print its fingerprint
PontSon.exe --reveal        print the secret
PontSon.exe --stop          stop, give the microphone back, close the window
PontSon.exe --restore       give the microphone back after a crash
PontSon.exe --help          the version and all the options
```

`--blind-test` and `--reveal` need the PontSon window to be open.

PontSon is a window program, so PowerShell does not wait for its answer. In a script, use the answer and it waits:

```powershell
(.\PontSon.exe --status | ConvertFrom-Json).running
```

## How it works

```
sound of the PC, without ChatGPT --+
                                   +--> CABLE Input ==> CABLE Output = the microphone Skydive uses
your voice, only if you ask -------+
```

- The sound comes from the process loopback capture of Windows (WASAPI), which can leave one program out.
- PontSon holds the cable for itself, so that no other program can slip its sound in.
- A second small process watches the first. If PontSon stops answering for about 15 seconds, it closes it and gives the microphone back.
- When the PC is busy, PontSon keeps a little more sound in reserve instead of leaving holes.

## If something goes wrong

PontSon says what is wrong in its window, in plain words, and continues by itself when it is fixed.

| What happens | What PontSon does | Tested |
|---|---|---|
| VB-Cable is missing | Says so and offers its official site. Changes nothing. | Acted out |
| VB-Cable is installed, but the PC was not restarted | Finds the cable under its temporary name. If it does not answer, asks for the restart. | The name only |
| Another program holds the cable | Says so and waits | Yes |
| Windows plays its sound into the cable, so you hear nothing | Lets go of the cable and says which setting to change | Acted out |
| "Listen to this device" is on for the cable | Stops sending, because it would make an endless echo | Acted out |
| Microphones are blocked in the Windows privacy settings | Says which setting to change | Acted out |
| You choose another output while it runs | Nothing changes: the sound is taken from the programs, not from the output | Sound on a second output: yes. Switching while it runs: no |
| Windows or another program changes the microphone while PontSon runs | Takes it back, and returns the newer choice when you stop. After 5 changes in a minute, turns red: Skydive may hear the room | Yes, with a stand-in for Windows: back in about 0.2 s. With the real Skydive: no |
| The cable was already your microphone before the start | Says so, with a button to the sound settings. Does not choose a microphone for you | Yes, with a stand-in for Windows |
| PontSon is killed or freezes | A second process gives the microphone back | Yes |
| Windows shuts down | Gives the microphone back first | With the messages Windows sends, not a real shutdown |
| The power goes out | Gives the microphone back at the next sign-in | The command: yes. A real power cut: no |
| Bluetooth headset | With **No, PC only**, its microphone stays closed. With **Yes, headphones**, Windows usually switches the headset to phone quality: choose another microphone in Windows. | No |

"Acted out" means that the tests made PontSon believe it, because we did not want to break the only test PC.

## Limits

- It has been tested on one PC, with Windows 11 in French. The English window has been tested, not an English Windows.
- Skydive hears the sound about 0.1 s after your loudspeakers.
- If you choose another microphone inside the ChatGPT app, Skydive listens to that one. PontSon warns you when it sees it.
- While PontSon runs, every program that uses the default microphone gets the sound of the PC, for example a video call.

## Build and test

In a terminal, in this folder:

```
.\build.cmd
.\tests\run.cmd
```

The first command makes `build\PontSon.exe`.

The build uses the C# compiler that is already inside Windows. There is nothing to download. The sound tests need VB-Cable. They play noise at about -60 dB. They never change your default microphone. A few of them open a real microphone for some seconds and throw the sound away.

## Remove it

Close PontSon, then delete `PontSon.exe` and the folder `%LOCALAPPDATA%\PontSon` (a short log, without any sound or device name). VB-Cable has its own uninstaller.

## Not affiliated

This is an independent community tool, made by VirtualVision Labs. It is not made, endorsed or supported by OpenAI or VB-Audio. "ChatGPT", "Skydive" and "VB-Cable" belong to their owners.

Designed and directed by VirtualVision Labs, built with AI agents.

---

## En français

**PontSon : Skydive, l'agent vocal de ChatGPT, entend enfin ton PC.** Musique, vidéos, jeux : il entend ce que tu entends. Outil indépendant, pas affilié à OpenAI.

[La vidéo de 45 secondes est en haut de la page](#pontson-let-chatgpt-skydive-hear-your-pc) : d'abord sans PontSon, puis avec. Elle est en anglais. GitHub la démarre muette : monte le son.

**À lire en premier : au départ, Skydive entend SEULEMENT le PC. Ta voix est coupée.** Si tu parles, il ne t'entend pas. Écris ta demande dans ChatGPT avant de le faire écouter.

Pour lui parler aussi, réponds à la question **Parler à Skydive en même temps?** dans la fenêtre :

- **Oui, écouteurs** (le mieux pour parler) : il t'entend en même temps que le PC.
- **Oui, haut-parleurs** : il t'entend seulement quand le PC et lui se taisent. Ton micro entend aussi les haut-parleurs : sinon, tout arriverait en double.

Ces deux choix ont été mesurés avec un faux Skydive et une fausse voix, pas encore essayés avec le vrai.

**Essayé avec le vrai Skydive, une fois, le 22 décembre 2026, PC en sourdine.** Sans PontSon : il n'a rien entendu. Avec PontSon : les 3 mots, les 2 bips, la flûte et le piano étaient justes; la guitare, fabriquée par ordinateur, est devenue « metallic tones ».

Il faut Windows 11, 64 bits. Windows 10 n'a pas été essayé.

1. Installe [VB-Cable](https://vb-audio.com/Cable/) (gratuit) depuis son site officiel, puis redémarre le PC. Regarde ensuite les réglages du son de Windows : si le câble est devenu tes haut-parleurs ou ton micro, rechoisis les tiens.
2. Télécharge `PontSon.exe` dans la page [Releases](../../releases), ouvre-le et clique **Faire entendre ce PC à Skydive**.
3. Pars Skydive dans l'application de bureau de ChatGPT, pas dans un navigateur. Si ChatGPT affiche « Paused » avec ta limite de la semaine, clique « Continue ».
4. Pour arrêter, clique **Arrêter et tout remettre**, ou ferme la fenêtre.

- Skydive ne s'entend pas lui-même.
- Ta voix n'est pas envoyée, sauf si tu le demandes. Si le micro de Windows change en cours de route, PontSon le reprend, mais Skydive peut entendre la pièce un instant.
- Ton micro revient comme avant à l'arrêt, même après une panne. Si Windows se servait déjà du câble comme micro, PontSon te le dit avant le départ et te laisse choisir.
- **Où va le son :** PontSon n'envoie rien sur Internet et n'enregistre aucun son. Mais Skydive, un service en ligne, entend tout ce que ton PC joue : les autres dans un appel, une vidéo privée, tes notifications. Arrête PontSon avant un appel privé.
- Pendant que PontSon roule, tout programme qui prend le micro par défaut reçoit le son du PC au lieu de ta voix, un appel vidéo par exemple.
- Si tu choisis un autre micro dans ChatGPT, Skydive écoute celui-là. PontSon t'avertit quand il le voit.
- Le programme n'est pas signé : Windows peut dire « Windows a protégé votre ordinateur » : choisis « Informations complémentaires », puis « Exécuter quand même ». Si le Contrôle intelligent des applications de Windows 11 est allumé, il peut le bloquer pour de bon.

La fenêtre est en français si ton Windows est en français.

## License

MIT
