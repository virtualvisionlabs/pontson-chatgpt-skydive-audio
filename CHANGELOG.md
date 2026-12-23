# Changelog

## 1.0.1

- If the Windows microphone changes while PontSon runs, PontSon takes it back and returns the newer choice when it stops. Before, it only showed a warning.
- If Windows already used the cable as the microphone, PontSon says so before the start and when it stops. Before, it said that your own microphone would come back.
- A real sound adapter with "cable" in its brand is no longer taken for VB-Cable.
- `--voice` refuses numbers. `--help` and `--status` give the version, and `--help` describes the exit codes correctly.
- The page says where the sound goes.

## 1.0.0

First version.

- Sends the sound of the PC to Skydive, without Skydive's own voice.
- Your voice is not sent unless you ask for it. With headphones, it goes together with the PC sound.
- Gives the Windows microphone back when it stops, when it crashes and when it is killed.
- Blind test with a sealed secret.
- Window in English and in French, command line for scripts.
