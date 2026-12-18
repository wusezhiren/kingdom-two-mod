using System.Reflection;
using KingdomThreeIslands.Core;
using KingdomThreeIslands.Patches;
using KingdomThreeIslands.Presenters;
using UnityEngine;
using Screen = BiomeSelect.Screen;

int checks = 0;
void Check(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!condition) throw new InvalidOperationException($"Line {line} failed");
    checks++;
}
var vertical = typeof(FiveIslandCarousel).GetMethod("Vertical", BindingFlags.NonPublic | BindingFlags.Static)!;
foreach (var count in new[] { 5, 6 })
for (int difficulty = 0; difficulty < 5; difficulty++)
{
    var carousel = new FiveIslandCarousel(new());
    carousel.Install();
    var m = Loader._Inst._biomeSelect = new();
    ProfileDrill.AwaitingIslandChoice = true;
    ProfileDrill.Final = 0;
    ProfileDrill.Pending = null;
    var cards = m._filteredBiomeSelectors;
    for (int i = 0; i < count; i++)
        cards.Add(new() { biomeIndex = i, rectXForm = new() { parent = m._biomeSelectorParent } });
    m._activeBiomeSelectorIndex = m._selectedBiome = count / 2;
    foreach (var d in Enum.GetValues<DifficultyData.DifficultyLevel>()) m._difficultySelectorsList.Add(new(d));
    bool Move(int dir) => (bool)vertical.Invoke(null, [m, dir])!;
    void Rotate()
    {
        cards.Add(cards[0]); cards.RemoveAt(0);
        m._selectedBiome = cards[m._activeBiomeSelectorIndex].biomeIndex;
    }
#if PRIVATE_BLOCK_DRILL
    Check(!Move(-1));
#else
    Check(Move(-1));
#endif
    carousel.Tick();
    Check(cards.Count == count + 1 && cards[m._activeBiomeSelectorIndex].biomeIndex == count / 2);
#if PRIVATE_BLOCK_DRILL
    Check(!Move(-1));
    ProfileDrill.PrivateIslandLauncher = false;
    Check(Move(-1));
    ProfileDrill.PrivateIslandLauncher = true;
#else
    Check(Move(-1));
#endif
    Rotate();
    Check(!Move(-1) && carousel.DifficultyVisible);
    while ((int)m._selectedDifficultyIndex != difficulty) m.ChangeSelectedDifficulty(Side.Right, false);
#if PRIVATE_BLOCK_DRILL
    void Skin()
    {
        Check(Move(-1) && m._selectedBiome == 0 && ProfileDrill.Pending?.Difficulty == difficulty);
        m._activeScreen = Screen.SkinSelect;
        m.BiomeSelected = true;
    }
    Skin();
    Check(!Move(1) && carousel.DifficultyVisible && !m.BiomeSelected && !m.SkinSelected &&
        m._targetScreenY == 15 && FiveIslandCarousel.Centered(m) && (int)m._selectedDifficultyIndex == difficulty);
    Check(!Move(1) && m._activeScreen == Screen.BiomeSelect && m._targetScreenY == 5 &&
        (int)m._selectedDifficultyIndex == 2);
    Rotate();
    Check(!Move(-1) && ProfileDrill.Final == 0);
    while (!FiveIslandCarousel.Centered(m)) Rotate();
    Check(!Move(-1) && carousel.DifficultyVisible);
    while ((int)m._selectedDifficultyIndex != difficulty) m.ChangeSelectedDifficulty(Side.Right, false);
    Skin();
    CampaignProbePatches.SelectionRevision++;
    Check(!Move(-1) && ProfileDrill.Final == 0);
    Check(!Move(1) && carousel.DifficultyVisible);
    Skin();
    m._lockedSkinSelectors.Add(m._filteredSkinSelectors[0]);
    Check(!Move(-1) && ProfileDrill.Final == 0);
    m._lockedSkinSelectors.Clear();
    Application.isFocused = false;
    Check(!Move(-1) && ProfileDrill.Final == 0);
    Application.isFocused = true;
    Check(Move(-1) && ProfileDrill.Final == 1);
    Check(!Move(-1) && ProfileDrill.Final == 1);
#else
    Check(!Move(-1));
    carousel.RefreshTrial(true);
    Check(carousel.Trial?.Difficulty == difficulty && ProfileDrill.Final == 0);
    Check(!Move(1) && carousel.DifficultyVisible && carousel.Trial == null);
    Check(!Move(1) && m._activeScreen == Screen.BiomeSelect && (int)m._selectedDifficultyIndex == 2);
#endif
    carousel.Stop();
    Check(cards.Count == count && cards.All(c => c.biomeIndex >= 0));
}
Console.WriteLine($"{checks} carousel checks passed");
