using System;
using System.Collections.Generic;
using Convai.Domain.DomainEvents.Runtime;
using Convai.Domain.DomainEvents.Session;
using Convai.Domain.DomainEvents.Transcript;
using Convai.Domain.EventSystem;
using Convai.Domain.Logging;
using Convai.Domain.Models;
using Convai.Runtime.Components;
using Convai.Runtime.Core.DependencyInjection;
using Convai.Runtime.Facades;
using Convai.Runtime.Presentation.Events;
using Convai.Tests.EditMode.Mocks;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using ILogger = Convai.Domain.Logging.ILogger;

namespace Convai.Tests.EditMode
{
    public class ConvaiEventRelayTests
    {
        private readonly List<GameObject> _createdObjects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _createdObjects)
                if (go != null)
                    Object.DestroyImmediate(go);
            _createdObjects.Clear();
        }

        [Test]
        public void SessionRelay_Publishes_State_Error_And_Lifecycle_Events_Once()
        {
            EventHub eventHub = CreateEventHub();
            using var eventsFacade = new ConvaiEvents(eventHub);
            ConvaiSessionEventRelay relay = CreateRelay<ConvaiSessionEventRelay>("SessionRelay");
            relay.BindForTesting(eventsFacade);

            int connectedCount = 0;
            int reconnectingCount = 0;
            int reconnectedCount = 0;
            int disconnectedCount = 0;
            int errorCount = 0;
            int usageLimitCount = 0;
            SessionStateChangedRelayData lastState = null;

            relay.OnConnected.AddListener(() => connectedCount++);
            relay.OnReconnecting.AddListener(() => reconnectingCount++);
            relay.OnReconnected.AddListener(() => reconnectedCount++);
            relay.OnDisconnected.AddListener(() => disconnectedCount++);
            relay.OnUsageLimitReached.AddListener(() => usageLimitCount++);
            relay.OnSessionError.AddListener(_ => errorCount++);
            relay.OnSessionStateChanged.AddListener(data => lastState = data);

            eventHub.Publish(SessionStateChanged.Create(SessionState.Connecting, SessionState.Connected, "session-1"));
            eventHub.Publish(SessionStateChanged.Create(SessionState.Connected, SessionState.Reconnecting, "session-1"));
            eventHub.Publish(SessionStateChanged.Create(SessionState.Reconnecting, SessionState.Connected, "session-1"));
            eventHub.Publish(SessionStateChanged.Create(SessionState.Connected, SessionState.Disconnected, "session-1"));
            eventHub.Publish(SessionError.Create("connection.timeout", "Timed out", "session-1"));
            eventHub.Publish(UsageLimitReached.Create("daily", "Daily usage exhausted"));

            Assert.AreEqual(1, connectedCount);
            Assert.AreEqual(1, reconnectingCount);
            Assert.AreEqual(1, reconnectedCount);
            Assert.AreEqual(1, disconnectedCount);
            Assert.AreEqual(1, errorCount);
            Assert.AreEqual(1, usageLimitCount);
            Assert.NotNull(lastState);
            Assert.AreEqual(SessionState.Disconnected, lastState.NewState);

            relay.enabled = false;
            eventHub.Publish(SessionStateChanged.Create(SessionState.Connecting, SessionState.Connected, "session-2"));

            Assert.AreEqual(1, connectedCount, "Disabled relay should unsubscribe from the facade.");
        }

        [Test]
        public void TranscriptRelay_Applies_FinalOnly_And_Character_Filter()
        {
            EventHub eventHub = CreateEventHub();
            using var eventsFacade = new ConvaiEvents(eventHub);
            ConvaiTranscriptEventRelay relay = CreateRelay<ConvaiTranscriptEventRelay>("TranscriptRelay");
            relay.ConfigureForTesting(finalOnly: true, ignoreInterimUpdates: true, characterIdFilter: "npc-1");
            relay.BindForTesting(eventsFacade);

            int characterCount = 0;
            int finalCharacterCount = 0;
            int playerCount = 0;
            int finalPlayerCount = 0;
            CharacterTranscriptRelayData lastCharacter = null;
            PlayerTranscriptRelayData lastPlayer = null;

            relay.OnCharacterTranscriptReceived.AddListener(data =>
            {
                characterCount++;
                lastCharacter = data;
            });
            relay.OnFinalCharacterTranscriptReceived.AddListener(_ => finalCharacterCount++);
            relay.OnPlayerTranscriptReceived.AddListener(data =>
            {
                playerCount++;
                lastPlayer = data;
            });
            relay.OnFinalPlayerTranscriptReceived.AddListener(_ => finalPlayerCount++);

            eventHub.Publish(CharacterTranscriptReceived.Create("npc-1", "Camila", "Interim", false));
            eventHub.Publish(CharacterTranscriptReceived.Create("npc-2", "Other", "Filtered", true));
            eventHub.Publish(CharacterTranscriptReceived.Create("npc-1", "Camila", "Final line", true));

            eventHub.Publish(PlayerTranscriptReceived.Create(
                "player-1",
                "You",
                "Streaming",
                false,
                turnId: "turn-1",
                messageId: "turn-1"));
            eventHub.Publish(PlayerTranscriptReceived.Create(
                "player-1",
                "You",
                "Stable",
                false,
                TranscriptionPhase.AsrFinal,
                turnId: "turn-1",
                messageId: "turn-1"));

            Assert.AreEqual(1, characterCount);
            Assert.AreEqual(1, finalCharacterCount);
            Assert.NotNull(lastCharacter);
            Assert.AreEqual("npc-1", lastCharacter.CharacterId);
            Assert.AreEqual("Final line", lastCharacter.Text);

            Assert.AreEqual(1, playerCount);
            Assert.AreEqual(1, finalPlayerCount);
            Assert.NotNull(lastPlayer);
            Assert.AreEqual("turn-1", lastPlayer.TurnId);
            Assert.AreEqual("Stable", lastPlayer.Text);
        }

        [Test]
        public void CharacterRelay_Forwards_Local_Character_Callbacks()
        {
            EventHub eventHub = CreateEventHub();
            var connectionService = new MockRoomConnectionService();
            var audioService = new MockRoomAudioService();
            var agentRegistry = new MockAgentRegistry();
            var logger = new TestLogger();

            var go = new GameObject("RelayCharacter");
            _createdObjects.Add(go);

            ConvaiCharacter character = go.AddComponent<ConvaiCharacter>();
            character.Configure("npc-1", "Camila");
            character.InjectDependencies(new ConvaiCharacterDependencies(
                eventHub,
                connectionService,
                audioService,
                agentRegistry,
                logger));

            agentRegistry.SetParticipantId("npc-1", "participant-1");

            ConvaiCharacterEventRelay relay = go.AddComponent<ConvaiCharacterEventRelay>();

            int speechStartedCount = 0;
            int speechStoppedCount = 0;
            int readyCount = 0;
            CharacterTranscriptRelayData transcript = null;
            CharacterEmotionRelayData emotion = null;
            CharacterTurnCompletedRelayData turn = null;

            relay.OnSpeechStarted.AddListener(() => speechStartedCount++);
            relay.OnSpeechStopped.AddListener(() => speechStoppedCount++);
            relay.OnCharacterReady.AddListener(() => readyCount++);
            relay.OnTranscriptReceived.AddListener(data => transcript = data);
            relay.OnEmotionChanged.AddListener(data => emotion = data);
            relay.OnTurnCompleted.AddListener(data => turn = data);

            eventHub.Publish(CharacterSpeechStateChanged.StartedSpeaking("participant-1"));
            eventHub.Publish(CharacterTtsTextChunk.Create("participant-1", "Hello there", isFinal: true));
            eventHub.Publish(CharacterEmotionChanged.Create("npc-1", "joy", 3));
            eventHub.Publish(CharacterTurnCompleted.Create("npc-1", "participant-1", true));
            eventHub.Publish(CharacterReady.Create("npc-1", "participant-1"));
            eventHub.Publish(CharacterSpeechStateChanged.StoppedSpeaking("participant-1"));

            Assert.AreEqual(1, speechStartedCount);
            Assert.AreEqual(1, speechStoppedCount);
            Assert.AreEqual(1, readyCount);
            Assert.NotNull(transcript);
            Assert.AreEqual("Camila", transcript.CharacterName);
            Assert.AreEqual("Hello there", transcript.Text);
            Assert.NotNull(emotion);
            Assert.AreEqual("joy", emotion.Emotion);
            Assert.NotNull(turn);
            Assert.IsTrue(turn.WasInterrupted);

            relay.enabled = false;
            eventHub.Publish(CharacterSpeechStateChanged.StartedSpeaking("participant-1"));

            Assert.AreEqual(1, speechStartedCount, "Disabled relay should unsubscribe from ConvaiCharacter callbacks.");
        }

        [Test]
        public void RelayEditors_Have_Actionable_Configuration_Warnings()
        {
            ConvaiSessionEventRelay sessionRelay = CreateRelay<ConvaiSessionEventRelay>("SessionRelayWarning");
            ConvaiTranscriptEventRelay transcriptRelay = CreateRelay<ConvaiTranscriptEventRelay>("TranscriptRelayWarning");
            ConvaiCharacterEventRelay characterRelay = CreateRelay<ConvaiCharacterEventRelay>("CharacterRelayWarning");

            Assert.IsNotEmpty(sessionRelay.GetConfigurationWarning());
            Assert.IsNotEmpty(transcriptRelay.GetConfigurationWarning());
            Assert.IsNotEmpty(characterRelay.GetConfigurationWarning());
        }

        private T CreateRelay<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _createdObjects.Add(go);
            return go.AddComponent<T>();
        }

        private static EventHub CreateEventHub() => new(new ImmediateScheduler());

        private sealed class ImmediateScheduler : IUnityScheduler
        {
            public void ScheduleOnMainThread(Action action) => action?.Invoke();
            public void ScheduleOnBackground(Action action) => action?.Invoke();
            public bool IsMainThread() => true;
        }

        private sealed class TestLogger : ILogger
        {
            public void Log(LogLevel level, string message, LogCategory category = LogCategory.SDK) { }

            public void Log(
                LogLevel level,
                string message,
                IReadOnlyDictionary<string, object> context,
                LogCategory category = LogCategory.SDK)
            {
            }

            public void Debug(string message, LogCategory category = LogCategory.SDK) { }

            public void Debug(
                string message,
                IReadOnlyDictionary<string, object> context,
                LogCategory category = LogCategory.SDK)
            {
            }

            public void Info(string message, LogCategory category = LogCategory.SDK) { }

            public void Info(
                string message,
                IReadOnlyDictionary<string, object> context,
                LogCategory category = LogCategory.SDK)
            {
            }

            public void Warning(string message, LogCategory category = LogCategory.SDK) { }

            public void Warning(
                string message,
                IReadOnlyDictionary<string, object> context,
                LogCategory category = LogCategory.SDK)
            {
            }

            public void Error(string message, LogCategory category = LogCategory.SDK) { }

            public void Error(
                string message,
                IReadOnlyDictionary<string, object> context,
                LogCategory category = LogCategory.SDK)
            {
            }

            public void Error(Exception exception, string message = null, LogCategory category = LogCategory.SDK) { }

            public void Error(
                Exception exception,
                string message,
                IReadOnlyDictionary<string, object> context,
                LogCategory category = LogCategory.SDK)
            {
            }

            public bool IsEnabled(LogLevel level, LogCategory category) => true;
        }
    }
}
