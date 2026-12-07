#if DUALROSTER_TESTING
namespace DualRoster.CareerMobility;

internal static class MobilityNativeChecks
{
    internal static void Run()
    {
        FeatureChecks.Check(Plugin.TestMode && File.Exists(Path.Combine(MessagePackStorage.PATH, ".dualroster-test-copy")),
            "political mobility validation uses an isolated career");
        var club = GlobalValues.DataTeam;
        var player = FindCandidate(DataPlayers.List, club);
        var staff = FindCandidate(DataStaffs.List, club);
        var clubCountry = club.Country;
        var playerCountry = player.Country;
        var staffCountry = staff.Country;
        var staffOwner = staff.TeamId;
        try
        {
            VerifyPair(club, player, staff, "Ukraine", "Russia");
            VerifyPendingOffer(club, player);
            VerifyPair(club, player, staff, "Cyprus", "Turkey");
            VerifyRelocation(club, player, "Belarus", "Lithuania", MobilityBarrier.Moderate);
            VerifyRelocation(club, staff, "Russia", "Poland", MobilityBarrier.High);
            VerifyRelocation(club, player, "Belarus", "Latvia", MobilityBarrier.High);
            VerifyRelocation(club, player, "Belarus", "Czechia", MobilityBarrier.Severe);
            VerifyRelocation(club, player, "Pakistan", "India", MobilityBarrier.High);
            club.Country = "Poland";
            FeatureChecks.Check(MarketBook.MayJoinByGender(player, club) == MarketVerdict.Allowed &&
                MarketBook.MayJoinByGender(staff, club) == MarketVerdict.Allowed,
                "an unrelated country pair keeps the stock AI recruitment verdict");

            club.Country = "Russia";
            staff.Country = "Ukraine";
            staff.TeamId = club.Id;
            FeatureChecks.Check(!CareerMobilityRules.RefusesMove(staff, club),
                "a current staff member can remain and renew inside the same club");
        }
        finally
        {
            club.Country = clubCountry;
            player.Country = playerCountry;
            staff.Country = staffCountry;
            staff.TeamId = staffOwner;
        }
        Plugin.Logger.LogInfo("COUNTRY MOBILITY NATIVE CHECKS PASSED");
    }

    private static void VerifyRelocation(DataTeam club, DataUser candidate, string nationality, string destination,
        MobilityBarrier barrier)
    {
        club.Country = destination;
        candidate.Country = nationality;
        var originalWage = candidate.ComputeWage(club.Id);
        FeatureChecks.Check(originalWage > 0, "the native candidate has a market wage for the fixture");
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(7), 12, candidate, club.Id, originalWage)
        {
            IsActiveNegolations = true
        };
        var observed = new List<(int Base, int Adjusted)>();
        var staged = DataOffers.ContractOffers;
        var booked = DataOffers.ContractTransfers;
        booked.Add(offer);
        try
        {
            FeatureChecks.Check(RelocationNegotiation.For(offer) == null,
                "the higher wage benchmark cannot reopen a booked deal");
        }
        finally { booked.Remove(offer); }

        staged.Add(offer);
        RelocationWageReferencePatch.ObserveWageForTest = (raw, adjusted) => observed.Add((raw, adjusted));
        try
        {
            FeatureChecks.Check(MarketBook.MayManagerSignForeigner(candidate) == MarketVerdict.Allowed,
                "a graded relocation barrier still allows the player or staff negotiation");
            var body = ContractEngine.BuildContractOfferEmailBody(offer);
            FeatureChecks.Check(body.Contains($"{CountryMobilityPolicy.WagePremium(barrier)}%", StringComparison.Ordinal),
                "the native contract correspondence includes the percentage");
            OfferResponseEngine.CreateSigningContractEmail(ContractEngine.Instance, offer);
            FeatureChecks.Check(observed.Any(pair => pair.Base > 0 &&
                pair.Adjusted == CountryMobilityPolicy.NegotiationWage(pair.Base, barrier) && pair.Adjusted > pair.Base),
                $"native contract response uses the {barrier} wage reference for {candidate.GetType().Name}");
            FeatureChecks.Check(offer.Salary == originalWage && candidate.ComputeWage(club.Id) == originalWage,
                "the quoted offer and wage calculations outside the negotiation keep their original figures");
        }
        finally
        {
            RelocationWageReferencePatch.ObserveWageForTest = null;
            staged.Remove(offer);
        }
    }

    private static void VerifyPendingOffer(DataTeam club, DataPlayer candidate)
    {
        var offer = new ContractOffer(GlobalValues.CurrentDate.AddDays(15), 12, candidate, club.Id, 600)
        {
            IsActiveNegolations = true
        };
        var staged = DataOffers.ContractOffers;
        var booked = DataOffers.ContractTransfers;
        staged.Add(offer);
        try
        {
            FeatureChecks.Check(CareerMobilityRules.RefusesOffer(offer), "a pre-existing unsigned offer is subject to the new rule");
            booked.Add(offer);
            try
            {
                FeatureChecks.Check(!CareerMobilityRules.RefusesOffer(offer), "an already booked transfer remains valid");
            }
            finally { booked.Remove(offer); }
            ContractEngine.Instance.AddToTransfer(offer);
            FeatureChecks.Check(!offer.IsActiveNegolations && !booked.ToArray().Any(move => move.Id == offer.Id),
                "confirming an unsigned move does not add it to the native transfer queue");
        }
        finally { staged.Remove(offer); }
    }

    private static T FindCandidate<T>(Il2CppSystem.Collections.Generic.IReadOnlyList<T> people, DataTeam club) where T : DataUser
    {
        var count = people.Cast<Il2CppSystem.Collections.Generic.IReadOnlyCollection<T>>().Count;
        for (var index = 0; index < count; index++)
        {
            var person = people[index];
            if (person != null && string.IsNullOrEmpty(person.TeamId) &&
                MarketBook.MayJoinByGender(person, club) == MarketVerdict.Allowed) return person;
        }
        throw new InvalidOperationException($"The career has no compatible free agent of type {typeof(T).Name}.");
    }

    private static void VerifyPair(DataTeam club, DataPlayer player, DataStaff staff, string nationality, string destination)
    {
        club.Country = destination;
        player.Country = staff.Country = nationality;
        FeatureChecks.Check(MarketBook.MayManagerSignForeigner(player) == MarketVerdict.ForeignPlayer &&
            MarketBook.MayManagerSignForeigner(staff) == MarketVerdict.ForeignPlayer,
            $"the native club contract and transfer gate refuses {nationality} → {destination}");
        FeatureChecks.Check(MarketBook.MayJoinByGender(player, club) == MarketVerdict.ForeignPlayer &&
            OfferResponseEngine.ShouldStaffRefuseOnPrestige(staff, club),
            $"native AI recruitment refuses {nationality} → {destination} for players and free staff");
    }
}
#endif
