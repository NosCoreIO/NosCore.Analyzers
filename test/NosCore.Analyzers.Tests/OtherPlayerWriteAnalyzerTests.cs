using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = NosCore.Analyzers.Test.CSharpAnalyzerVerifier<
    NosCore.Analyzers.Analyzers.OtherPlayerWriteAnalyzer>;

namespace NosCore.Analyzers.Tests
{
    [TestClass]
    public class OtherPlayerWriteAnalyzerTests
    {
        private const string Source = @"
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public struct PlayerComponentBundle
{
    public long Gold { get; set; }
    public Task OnPlayersMapAsync(Action change) => Task.CompletedTask;
}

public class ClientSession
{
    public PlayerComponentBundle Character;
    public Task<bool> TryWithPartnerAsync(Action change) => Task.FromResult(true);
}

public interface ISessionRegistry
{
    bool TryGetCharacter(long id, out PlayerComponentBundle character);
    ClientSession GetSessionByCharacterId(long id);
    List<PlayerComponentBundle> GetCharacters();
}

public class Handler
{
    public async Task Handle(ISessionRegistry registry, ClientSession session, PlayerComponentBundle own)
    {
        await Task.Yield();
        BODY
    }
}";

        [TestMethod]
        [DataRow("if (registry.TryGetCharacter(1, out var other)) { {|#0:other.Gold|} = 5; }")]
        [DataRow("if (registry.TryGetCharacter(1, out var other)) { {|#0:other.Gold|} += 5; }")]
        [DataRow("if (registry.TryGetCharacter(1, out var other)) { {|#0:other.Gold|}++; }")]
        [DataRow("var other = registry.GetSessionByCharacterId(1).Character; {|#0:other.Gold|} = 5;")]
        [DataRow("if (registry.GetSessionByCharacterId(1)?.Character is { } other) { {|#0:other.Gold|} = 5; }")]
        [DataRow("var other = registry.GetSessionByCharacterId(1); {|#0:other.Character.Gold|} = 5;")]
        [DataRow("{|#0:registry.GetSessionByCharacterId(1).Character.Gold|} = 5;")]
        public async Task ADirectWriteToAnotherPlayerIsReported(string body) =>
            await VerifyCS.VerifyAnalyzerAsync(Source.Replace("BODY", body),
                VerifyCS.Diagnostic().WithLocation(0).WithArguments("Gold"));

        [TestMethod]
        [DataRow("own.Gold = 5;")]
        [DataRow("session.Character.Gold = 5;")]
        [DataRow("if (registry.TryGetCharacter(1, out var other)) { own.Gold = other.Gold; }")]
        [DataRow("if (registry.TryGetCharacter(1, out var other)) { await other.OnPlayersMapAsync(() => other.Gold = 5); }")]
        [DataRow("if (registry.TryGetCharacter(1, out var other)) { await session.TryWithPartnerAsync(() => other.Gold = 5); }")]
        public async Task AWriteInTurnIsNotReported(string body) =>
            await VerifyCS.VerifyAnalyzerAsync(Source.Replace("BODY", body));
    }
}
