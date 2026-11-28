# Project Overview
- Game Title: Court (working project name).
- High-Level Concept: Configure the existing courthouse character Camila to hear the player's speech, answer through Convai, and animate her mouth in sync with the spoken response. Preserve the existing environment and character assets.
- Players: Local player talking to an AI character; broader multiplayer scope unchanged.
- Inspiration / Reference Games: Not specified; no new design direction required for this integration.
- Tone / Art Direction: Existing 3D courthouse and Camila character.
- Target Platform: Standalone Windows 64-bit; existing XR setup retained.
- Screen Orientation / Resolution: Existing settings retained; no resolution changes.
- Render Pipeline: Performance URP Config, Unity 6000.3.10f1.

# Game Mechanics
## Core Gameplay Loop
Speak naturally into the microphone, allow automatic end-of-turn detection, hear Camila's context-relevant Convai response, and continue the conversation. Her facial movement follows her response audio, not the player's microphone.
## Controls and Input Methods
User selected hands-free conversation rather than hold-to-talk. Use the installed SDK's native room microphone and turn-taking systems. Preserve the New Input System and existing XR controls. No O-key controller is needed. Microphone permission/device selection and a valid network connection are prerequisites. Recommend headphones during testing to avoid feedback.

# UI
No new UI or redesign is planned. Retain existing interfaces. Test flow: `Enter scene -> microphone/session connects -> speak -> pause -> Camila answers with lip sync`. Report connection or device failures through existing SDK diagnostics; do not expose credentials.

# Key Asset & Context
- `Assets/Scenes/CourtGame.unity`: contains Camila with enabled ConvaiCharacter, ConvaiPlayer, ConvaiAudioOutput, AudioSource, and ConvaiLipSyncComponent; manager and room manager are present.
- `Assets/UMA_Creates/ConvaiLipSyncMapAsset.asset`: assigned mapping profile is `cc4_extended`; inspected mappings have empty targetNames. Verify SDK fallback semantics before treating this as a defect.
- `Assets/Convai SDK For Unity/Samples/LipSyncSample/Characters/Camila/Camila.Fbx`: existing skinned character; body has 148 blendshapes, including Jaw_Open, Mouth_Close, and V_Open. Do not regenerate, rig, or modify the model.
- SDK sources (read-only references): TurnTakingOptions.cs, ConvaiPlayer.cs, ConvaiLipSyncComponent.cs, room manager and lip-sync mapping/playback implementation and their tests.
- Room manager currently uses inline configuration, ConnectOnStart=true, HandsFree mode, custom turn detection, and default initial server STT. Remote character audio is enabled; output uses 3D audio.
- `Assets/Scripts/ConvaiInput.cs` only logs O presses and has no microphone implementation; it was not found attached to Camila.
- `Assets/Scripts/BoneLipSync.cs` uses audio spectrum jaw rotation; it was not found attached to Camila. Do not add a competing bone driver.
- Credentials are believed configured by user but are not verified. Validate presence and actual authentication without displaying secrets.
- Scene direct dependencies inspected using AssetDatabase.GetDependencies because a dedicated dependency tool was unavailable. Before editing mapping, inspect its dependents and isolate changes if shared.

# Implementation Steps
1. Complete configuration and impact audit. Inspect room and character identity/configuration readiness with redacted results; inspect microphone startup, active-character selection, audio listener and attenuation, mapping semantics, transport profile negotiation, and component lifecycle wiring. Resolve mapping dependencies/dependents before any edits. Dependencies: none.
2. Configure native hands-free conversation in CourtGame. Retain automatic connect, ensure microphone publication and backend STT enabled for hands-free mode, and validate custom silence/max-turn settings; prefer SDK defaults unless current settings demonstrably prevent turn completion. Do not introduce custom networking, polling input, or modify SDK source. Dependencies: Step 1.
3. Repair facial configuration only where audit demonstrates a mismatch. Confirm cc4_extended transport/profile agreement and mapping to Camila's actual shape names. If empty targets do not resolve automatically, create an isolated character mapping under Assets/Characters/Camila/ and assign it in CourtGame rather than changing a shared asset. Use supported SDK mapping facilities. Validate target renderers, normalization, neutral reset and audio playback clock. Dependencies: Steps 1–2.
4. Verify audible playback through existing ConvaiAudioOutput and the correct listener. Adjust scene audio settings only if spatial attenuation or listener wiring blocks audibility. Preserve XR behavior. Dependencies: Steps 1–3.
5. Perform runtime verification after approval, with user speech for a real end-to-end check. Test connection, microphone publication, recognized turn, response audio, facial frame delivery and visible synchronized mouth motion. If network/authentication fails, report the blocker separately from local animation validation. Dependencies: Steps 2–4.
6. Save only necessary scene/mapping changes and summarize actual outcomes and remaining service-side requirements. Do not claim a successful live conversation from static configuration alone. Dependencies: Step 5.

# Verification & Testing
- No compilation errors; SDK source and compatibility guards unchanged.
- Configuration checks: manager/room enabled, valid local IDs/credentials present, single intended character selected, hands-free microphone unmuted/published, server STT and turn detection operative.
- Mapping checks: SDK resolves non-empty effective targets; each mapped target exists on assigned meshes; unsupported shapes handled without errors. Use relevant existing mapping, transport-default and lip-sync component tests where available.
- Live manual test: ask Camila a question, pause naturally, confirm a relevant audible answer and mouth motion synchronized to her voice. Repeat at least three turns.
- Silence: no persistent mouth opening after completion; no microphone-driven mouth motion while only the player speaks.
- Edge cases: microphone absent/permission denied, invalid credentials, network failure, interrupted/reconnected session, background noise and speaker feedback. Failures produce actionable diagnostics without secrets.
- Check body Animator does not overwrite facial output; verify neutral reset after interruption and disable/re-enable.
- Validate Windows player microphone/audio behavior separately from Editor if a build is available; preserve existing XR controls and scene visuals.
