using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using InsightsSamples.Common;
using UnityEngine;

namespace InsightsSamples.OfflineCapture
{
    /// <summary>
    /// Sample 20: training where there's no network. The SDK keeps each session on disk and uploads it once the device
    /// is online. The app shows what's waiting, names each learner offline, and can clear the queue.
    /// </summary>
    public class OfflineCaptureSample : MonoBehaviour, ISampleLifecycle
    {
        // A short check (an assessment, as in sample 02), so each operator's session has records to upload.
        private const string Check = "haul_truck_preshift_check";
        private const string LastCheckEntry = "last_preshift_check";

        [SerializeField] private TrailerConsole station;

        private bool _checkOpen;

        private void OnEnable()
        {
            station.OperatorPicked += HandleOperatorPicked;
            station.CheckStarted += HandleCheckStarted;
            station.CheckFinished += HandleCheckFinished;
            station.LastCheckRequested += HandleLastCheckRequested;
            station.EndOfShiftRequested += HandleEndOfShiftRequested;
            station.ClearQueueConfirmed += HandleClearQueueConfirmed;
            Abxr.OnAuthCompleted += HandleAuthCompleted;
            Abxr.OnUserDataSyncCompleted += HandleUserDataSynced;
            Abxr.OnUploadStatusChanged += ShowUploadStatus;
        }

        private void OnDisable()
        {
            station.OperatorPicked -= HandleOperatorPicked;
            station.CheckStarted -= HandleCheckStarted;
            station.CheckFinished -= HandleCheckFinished;
            station.LastCheckRequested -= HandleLastCheckRequested;
            station.EndOfShiftRequested -= HandleEndOfShiftRequested;
            station.ClearQueueConfirmed -= HandleClearQueueConfirmed;
            Abxr.OnAuthCompleted -= HandleAuthCompleted;
            Abxr.OnUserDataSyncCompleted -= HandleUserDataSynced;
            Abxr.OnUploadStatusChanged -= ShowUploadStatus;
        }

        public void OnSampleEnter()
        {
            // WebGL stays online-only: a browser keeps nothing on disk, so there's no upload queue to show or clear.
            station.ShowOfflineCaptureAvailable(Application.platform != RuntimePlatform.WebGLPlayer);
            // OnUploadStatusChanged fires only when something changes, so show where things stand now. With the Insights
            // device service installed (Android), the service queues and sends records itself, and this reads empty.
            ShowUploadStatus(Abxr.GetUploadStatus());
        }

        // Raised about once a second while records are recorded or sent, and at once when everything has uploaded.
        private void ShowUploadStatus(Abxr.UploadStatus status) =>
            station.ShowUploadStatus(status.PendingRecords, status.PendingSessions, status.UploadedRecords);

        private void HandleOperatorPicked(Operator next)
        {
            // Hand the headset over as in sample 15: end this operator's session, then start the next one's. Offline,
            // the ended session waits on disk and uploads as itself once the device is online.
            Abxr.EndSession();
            ShellSignals.ReportSessionEnded();
            Abxr.StartNewSession();

            // Name the operator straight away. The SDK keeps the user data with the new session and sends it once the
            // session signs in, which offline waits until the session uploads.
            Abxr.SetUserData(next.Id, new Abxr.Dict { ["first_name"] = next.FirstName, ["site_id"] = next.SiteId });
        }

        private void HandleAuthCompleted(bool success, string errorMessage)
        {
            // Offline, an org whose last config asked for an email or text sign-in still asks, and reports true once
            // it's answered. A PIN needs a connection, so it reports false until the device is online. Either way, the
            // session keeps recording. That false, and the one that says the SDK is retrying in the background, mean the
            // sign-in is still under way. Any other false (credentials refused, no organization identity) ends it for
            // this session, and only a new session signs in again.
            var stillSigningIn = !success && errorMessage != null &&
                                 (errorMessage == "A connection is needed to sign in with a PIN." ||
                                  errorMessage.Contains("retrying in the background"));
            station.ShowSignIn(success, stillSigningIn, errorMessage);
        }

        private void HandleUserDataSynced(bool success, string errorMessage)
        {
            // User data set before sign-in is sent just after OnAuthCompleted(true), so the operator is named in
            // Insights once this reports success, not when sign-in does.
            station.ShowUserDataSynced(success, errorMessage);
        }

        private void HandleCheckStarted()
        {
            Abxr.EventAssessmentStart(Check);
            _checkOpen = true;
        }

        private void HandleCheckFinished(bool allClear)
        {
            _checkOpen = false;
            Abxr.EventAssessmentComplete(Check, allClear ? 100 : 0, allClear ? Abxr.EventStatus.Pass : Abxr.EventStatus.Fail);

            // Offline, storage writes wait with the session and upload with it. KeepLatest suits that: a write that
            // uploads late never replaces one saved since.
            var lastCheck = new Abxr.Dict
            {
                ["result"] = allClear ? "all_clear" : "defect_found",
                ["completed_at"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
            };
            Abxr.StorageSetEntry(LastCheckEntry, lastCheck, Abxr.StorageScope.User, Abxr.StoragePolicy.KeepLatest);
        }

        private void HandleLastCheckRequested()
        {
            // Reading needs a connection. Offline the callback gets null, which doesn't mean nothing is saved: show it
            // as unknown, and never write a default over it, or the default uploads later as the newest value.
            StartCoroutine(Abxr.StorageGetEntry(LastCheckEntry, Abxr.StorageScope.User, HandleLastCheckLoaded));
        }

        private void HandleLastCheckLoaded(List<Dictionary<string, string>> entries)
        {
            var last = entries?.LastOrDefault();
            station.ShowLastCheck(entries != null, last != null && last.TryGetValue("result", out var result) ? result : null);
        }

        private void HandleEndOfShiftRequested()
        {
            // Before the headset is switched off for the night: anything still waiting uploads only once it's online.
            station.ShowEndOfShift(Abxr.GetPendingUploadCount());
        }

        private void HandleClearQueueConfirmed()
        {
            // Deletes every record not yet uploaded, from every session, this one included, without ending the session.
            // It can't be undone, so the console asks first. Use it to reset a shared headset after a demo or a test run.
            Abxr.ClearQueuedData();
        }

        public void OnSampleExit()
        {
            // Leaving mid-check: close it as Incomplete, as in sample 02.
            if (!_checkOpen) return;
            _checkOpen = false;
            Abxr.EventAssessmentComplete(Check, 0, Abxr.EventStatus.Incomplete);
        }
    }
}
