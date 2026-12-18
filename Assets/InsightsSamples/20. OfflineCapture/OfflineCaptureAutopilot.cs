using System.Collections;
using InsightsSamples.Common;
using UnityEngine;

namespace InsightsSamples.OfflineCapture
{
    /// <summary>
    /// Two operators share the headset, each in a session of their own. Pass: both checks are all clear. Fail: the
    /// second operator finds a defect. It never clears the queue, which would delete data for good.
    /// </summary>
    public class OfflineCaptureAutopilot : MonoBehaviour, ISampleAutopilot
    {
        private const float HandOverWaitSeconds = 10f;

        [SerializeField] private TrailerConsole station;

        public IEnumerator Run(SampleOutcome outcome, AutopilotDriver driver)
        {
            for (var i = 0; i < station.OperatorButtons.Length; i++)
            {
                yield return driver.Click(station.OperatorButtons[i]);
                yield return driver.Click(station.StartCheckButton);
                var last = i == station.OperatorButtons.Length - 1;
                yield return driver.Click(outcome == SampleOutcome.Fail && last ? station.DefectButton : station.AllClearButton);
                // After the last operator too: the next run or sample hands the headset over again.
                yield return WaitForHandOver();
            }
        }

        // In a browser, a session ended before it signs in and syncs the operator's user data can't send everything it
        // recorded. A person takes longer than that to hand over; at a fast pace, wait for it, but never for long.
        // Offline or signed out, sign-in reports a failure at once, so there's nothing to wait for.
        private IEnumerator WaitForHandOver()
        {
            var until = Time.unscaledTime + HandOverWaitSeconds;
            while (Time.unscaledTime < until && !(station.SignInSettled && (!station.SignedIn || station.UserDataSynced)))
                yield return null;
        }
    }
}
