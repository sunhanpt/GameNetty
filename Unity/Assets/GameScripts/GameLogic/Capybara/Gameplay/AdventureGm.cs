using System.Collections.Generic;
using System.Linq;
#if !CAPYBARA_SERVER && (UNITY_EDITOR || DEVELOPMENT_BUILD)
using UnityEngine;
#endif

namespace CapybaraRebuild
{
    public sealed partial class Adventure
    {
        internal IEnumerable<(int id, string name)> GmLevels(int mode) =>
            mode == 0 ? data.chapters.Select(chapter => (chapter.id, chapter.name)) :
                data.challengeHeaders.Where(challenge => challenge.Mode == mode).Select(challenge => (challenge.Id, challenge.Name));

        // The caller retains this Adventure and uses the returned instance only for the test run.
#if !CAPYBARA_SERVER && (UNITY_EDITOR || DEVELOPMENT_BUILD)
        internal Adventure CreateGmRun(int mode, int id, int seed)
        {
            var chapter = mode == 0 ? data.chapters.ById(id) : null;
            challenges.TryGetValue((mode, id), out var challenge);
            if (chapter == null && challenge == null) return null;

            var profile = JsonUtility.FromJson<Profile>(JsonUtility.ToJson(Profile));
            var test = new Adventure(data, new Save { profile = profile }, null, localDate);
            if (chapter != null)
                test.BeginChapter(chapter, seed, false);
            else
            {
                if (mode == 6)
                {
                    profile.dailyRewardDate = null;
                    profile.dailyRewardStage = 0;
                }
                test.BeginChallenge(challenge, seed);
            }
            return test;
        }

#endif
    }
}
