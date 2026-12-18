using System;
using InsightsSamples.Common;
using TMPro;
using UnityEngine;

namespace InsightsSamples.OfflineCapture
{
    public readonly struct Operator
    {
        public readonly string Id;
        public readonly string FirstName;
        public readonly string LastName;
        public readonly string SiteId;

        public Operator(string id, string firstName, string lastName, string siteId)
        {
            Id = id;
            FirstName = firstName;
            LastName = lastName;
            SiteId = siteId;
        }

        public string Name => $"{FirstName} {LastName}";
    }

    /// <summary>
    /// The shared headset in a quarry's training trailer, which has no Wi-Fi. Operators badge in on the console and
    /// run a pre-shift check; the charging cart's board shows what's waiting to upload.
    /// </summary>
    public class TrailerConsole : MonoBehaviour
    {
        private const float ConfirmSeconds = 5f;

        public static readonly Operator[] Operators =
        {
            new Operator("E-3101", "Ana", "Ruiz", "quarry_north"),
            new Operator("E-3102", "Ben", "Okafor", "quarry_north"),
        };

        [SerializeField] private Material material;
        [SerializeField] private GameObject cartModel;
        [SerializeField] private GameObject headsetModel;

        private TextMeshPro _console;
        private TextMeshPro _board;
        private Operator? _operator;
        private bool _checkOpen;
        private string _signIn = "";
        private bool _signInEnded;
        private string _userDataSync = "";
        private string _message = "Badge in: pick who's training.";
        private bool _offlineCapture = true;
        private int _pendingRecords;
        private int _pendingSessions;
        private int _uploadedRecords;
        private string _boardMessage = "";
        private bool _endOfShift;
        private float _confirmUntil;
        private string _lastCheckFor;

        public event Action<Operator> OperatorPicked;
        public event Action CheckStarted;
        public event Action<bool> CheckFinished;
        public event Action LastCheckRequested;
        public event Action EndOfShiftRequested;
        public event Action ClearQueueConfirmed;

        public StationInteractable[] OperatorButtons { get; private set; }
        public StationInteractable StartCheckButton { get; private set; }
        public StationInteractable AllClearButton { get; private set; }
        public StationInteractable DefectButton { get; private set; }
        public StationInteractable LastCheckButton { get; private set; }
        public StationInteractable EndOfShiftButton { get; private set; }
        public StationInteractable ClearButton { get; private set; }

        /// <summary>The current operator's sign-in has reported a result, success or not.</summary>
        public bool SignInSettled { get; private set; }
        public bool SignedIn { get; private set; }
        /// <summary>The current operator's user data has finished syncing, success or not.</summary>
        public bool UserDataSynced { get; private set; }

        private bool Confirming => Time.unscaledTime < _confirmUntil;

        private void Awake()
        {
            BuildConsole(StationBuilder.Group(transform, "Console", new Vector3(-0.5f, 1.45f, 0.75f)));
            BuildCart(StationBuilder.Group(transform, "Cart", new Vector3(0.95f, 0, 0.75f)));
            Refresh();
        }

        private void Update()
        {
            // An unanswered "press again" lapses, so a stray press later can't delete anything.
            if (_confirmUntil > 0 && !Confirming)
            {
                _confirmUntil = 0;
                Refresh();
            }
        }

        public void ShowOfflineCaptureAvailable(bool available)
        {
            _offlineCapture = available;
            Refresh();
        }

        public void ShowUploadStatus(int pendingRecords, int pendingSessions, int uploadedRecords)
        {
            _pendingRecords = pendingRecords;
            _pendingSessions = pendingSessions;
            _uploadedRecords = uploadedRecords;
            if (pendingRecords == 0) _confirmUntil = 0;
            Refresh();
        }

        /// <summary>stillSigningIn: the sign-in failed for now but is still under way, and the session keeps recording.</summary>
        public void ShowSignIn(bool success, bool stillSigningIn, string errorMessage)
        {
            SignInSettled = true;
            SignedIn = success;
            _signInEnded = !success && !stillSigningIn;
            _signIn = success ? "<color=#05DA98>Signed in</color>"
                : stillSigningIn ? $"<color=#F5B841>Not signed in yet:</color> {errorMessage}"
                : $"<color=#E5484D>Not signed in:</color> {errorMessage} Badge in again to retry.";
            Refresh();
        }

        public void ShowUserDataSynced(bool success, string errorMessage)
        {
            // Before this operator signs in, a report is the previous operator's sync, cut short by the hand-over.
            if (!SignedIn) return;
            UserDataSynced = true;
            _userDataSync = success ? " · operator named" : $" · <color=#F5B841>user data not synced:</color> {errorMessage}";
            Refresh();
        }

        /// <summary>readSucceeded is false when the read returned nothing usable; result is null when nothing is saved.</summary>
        public void ShowLastCheck(bool readSucceeded, string result)
        {
            // A reply that lands after the next operator badged in belongs to the previous one.
            if (_operator?.Id != _lastCheckFor) return;
            _message = !readSucceeded ? "Last check: <color=#F5B841>can't tell right now</color> (offline, not signed in, or nothing saved yet). The console saves no default over it."
                : result == null ? $"Last check: none saved for {_operator?.FirstName ?? "this operator"} yet."
                : $"Last check: {(result == "all_clear" ? "<color=#05DA98>all clear</color>" : "<color=#E5484D>defect found</color>")}.";
            Refresh();
        }

        public void ShowEndOfShift(int pendingRecords)
        {
            _pendingRecords = pendingRecords;
            _endOfShift = true;
            Refresh();
        }

        private void PickOperator(Operator next)
        {
            // Badging in again keeps the operator's session while it's signed in or still signing in: handing the headset
            // to the same person would start an empty one. After a sign-in that ended (refused, say), a new session is the
            // only way to try again.
            if (_operator?.Id == next.Id && !_signInEnded)
            {
                _message = $"{next.Name} is already badged in. Start the pre-shift check.";
                Refresh();
                return;
            }
            _operator = next;
            _signIn = "Signing in…";
            _signInEnded = false;
            _userDataSync = "";
            SignInSettled = false;
            SignedIn = false;
            UserDataSynced = false;
            _boardMessage = "";
            _message = $"Badged in: {next.Name}. Start the pre-shift check.";
            OperatorPicked?.Invoke(next);
            Refresh();
        }

        private void StartCheck()
        {
            _checkOpen = true;
            _message = "Walk-around: tyres, brakes, lights, and the horn.";
            CheckStarted?.Invoke();
            Refresh();
        }

        private void FinishCheck(bool allClear)
        {
            _checkOpen = false;
            _message = allClear ? "<color=#05DA98><b>Check passed: all clear.</b></color>" : "<color=#E5484D><b>Defect found: the truck stays parked.</b></color>";
            CheckFinished?.Invoke(allClear);
            Refresh();
            SampleEvents.ReportFinished(allClear ? SampleOutcome.Pass : SampleOutcome.Fail);
        }

        private void PressClear()
        {
            if (!Confirming)
            {
                _confirmUntil = Time.unscaledTime + ConfirmSeconds;
                Refresh();
                return;
            }
            _confirmUntil = 0;
            _endOfShift = false;
            _boardMessage = "Queue cleared: nothing recorded so far will upload.";
            ClearQueueConfirmed?.Invoke();
            Refresh();
        }

        private void Refresh()
        {
            if (_console == null) return;
            var who = _operator.HasValue ? $"{_operator.Value.Name} · {_operator.Value.Id}" : "<color=#FFFFFF99>nobody yet</color>";
            var signIn = _signIn.Length > 0 ? $"\n<size=70%><color=#FFFFFF99>Sign-in:</color> {_signIn}{_userDataSync}</size>" : "";
            _console.text = $"<b>PRE-SHIFT CHECK · HAUL TRUCK 7</b>\n<size=80%>Operator: {who}</size>{signIn}\n<size=75%>{_message}</size>";

            for (var i = 0; i < OperatorButtons.Length; i++) OperatorButtons[i].Interactable = !_checkOpen;
            StartCheckButton.Interactable = _operator.HasValue && !_checkOpen;
            AllClearButton.Interactable = _checkOpen;
            DefectButton.Interactable = _checkOpen;
            LastCheckButton.Interactable = _operator.HasValue && !_checkOpen;

            EndOfShiftButton.Interactable = _offlineCapture;
            ClearButton.Interactable = _offlineCapture && _pendingRecords > 0;
            StationBuilder.SetLabel(ClearButton, Confirming ? "Press again to delete" : "Clear queued data");
            ClearButton.SetBaseColor(Confirming ? UiKit.Red : UiKit.NavyLighter);

            if (!_offlineCapture)
            {
                _board.text = "<b>UPLOAD QUEUE</b>\n<size=70%>In a browser the SDK sends records while the page is open and keeps " +
                              "nothing offline. Offline capture is for Android, headset, and desktop builds.</size>";
                return;
            }
            var waiting = _pendingRecords == 0
                ? "<color=#05DA98><b>Nothing queued in the app</b></color>"
                : $"<color=#F5B841><b>{Plural(_pendingRecords, "record")} waiting</b></color>" +
                  (_pendingSessions > 0 ? $" in {Plural(_pendingSessions, "session")}" : "");
            var note = Confirming ? $"<color=#F5B841>This deletes {Plural(_pendingRecords, "record")} for good. Press again to confirm.</color>"
                : _endOfShift ? EndOfShiftNote()
                : _boardMessage;
            var message = note.Length > 0 ? $"\n<size=65%>{note}</size>" : "";
            _board.text = $"<b>UPLOAD QUEUE</b>\n<size=85%>{waiting}</size>\n<size=65%><color=#FFFFFF99>Uploaded since launch: {_uploadedRecords}</color></size>{message}";
        }

        private string EndOfShiftNote() => _pendingRecords == 0
            ? "<color=#05DA98>The app has nothing left to upload: safe to switch off.</color>"
            : $"<color=#F5B841>{Plural(_pendingRecords, "record")} still to upload: keep the headset on and connected until they're sent.</color>";

        private static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

        private void BuildConsole(Transform root)
        {
            StationBuilder.Display(root, new Vector2(1.4f, 0.8f), material, stand: true);
            _console = StationBuilder.Text(root, "", new Vector3(0, 0.12f, -0.025f), 0.55f, Color.white, 1.3f, 0.5f, TextAlignmentOptions.TopLeft);

            OperatorButtons = new StationInteractable[Operators.Length];
            for (var i = 0; i < Operators.Length; i++)
            {
                var person = Operators[i];
                OperatorButtons[i] = StationBuilder.Button(root, person.Name, new Vector3(-0.5f + i * 0.4f, -0.2f, -0.03f), new Vector2(0.36f, 0.1f), material, UiKit.Purple, 0.3f);
                OperatorButtons[i].Activated += _ => PickOperator(person);
            }
            LastCheckButton = StationBuilder.Button(root, "Last check", new Vector3(0.48f, -0.2f, -0.03f), new Vector2(0.34f, 0.1f), material, UiKit.NavyLighter, 0.28f);
            LastCheckButton.Activated += _ =>
            {
                _lastCheckFor = _operator?.Id;
                LastCheckRequested?.Invoke();
            };

            StartCheckButton = StationBuilder.Button(root, "Start check", new Vector3(-0.5f, -0.33f, -0.03f), new Vector2(0.36f, 0.1f), material, UiKit.Purple, 0.3f);
            StartCheckButton.Activated += _ => StartCheck();
            AllClearButton = StationBuilder.Button(root, "All clear", new Vector3(-0.1f, -0.33f, -0.03f), new Vector2(0.36f, 0.1f), material, UiKit.Purple, 0.3f);
            AllClearButton.Activated += _ => FinishCheck(true);
            DefectButton = StationBuilder.Button(root, "Defect found", new Vector3(0.3f, -0.33f, -0.03f), new Vector2(0.36f, 0.1f), material, UiKit.NavyLighter, 0.3f);
            DefectButton.Activated += _ => FinishCheck(false);
        }

        private void BuildCart(Transform root)
        {
            if (cartModel != null)
            {
                // Three headsets charging and one bay empty: the shared headset is out with the operator.
                var cart = StationBuilder.Model(root, "Cart Model", cartModel, Vector3.zero, Vector3.one).transform;
                for (var i = 0; i < 4; i++)
                {
                    var docked = i < 3;
                    if (docked && headsetModel != null)
                        StationBuilder.Model(root, "Headset", headsetModel, new Vector3(-0.36f + i * 0.24f, 0.915f, -0.06f), Vector3.one);
                    StationBuilder.Glow(cart.Find($"Bay Light {i + 1}").gameObject, PropColors.SafetyGreen, docked);
                }
            }
            else
            {
                StationBuilder.Block(root, "Cart", new Vector3(0, 0.45f, 0), new Vector3(1.0f, 0.82f, 0.5f), material, PropColors.Steel);
                StationBuilder.Block(root, "Top", new Vector3(0, 0.88f, 0), new Vector3(1.04f, 0.04f, 0.54f), material, PropColors.DarkSteel);
            }

            // The cart's board stands behind the charging bays.
            var board = StationBuilder.Group(root, "Board", new Vector3(0, 1.4f, 0.2f));
            StationBuilder.Block(board, "Board Post", new Vector3(0, -0.36f, 0.05f), new Vector3(0.05f, 0.3f, 0.05f), material, PropColors.DarkSteel);
            StationBuilder.Display(board, new Vector2(0.86f, 0.5f), material, stand: false);
            _board = StationBuilder.Text(board, "", new Vector3(0, 0.06f, -0.025f), 0.5f, Color.white, 0.78f, 0.34f, TextAlignmentOptions.TopLeft);
            EndOfShiftButton = StationBuilder.Button(board, "End of shift", new Vector3(-0.2f, -0.17f, -0.03f), new Vector2(0.34f, 0.09f), material, UiKit.Purple, 0.26f);
            EndOfShiftButton.Activated += _ => EndOfShiftRequested?.Invoke();
            ClearButton = StationBuilder.Button(board, "Clear queued data", new Vector3(0.2f, -0.17f, -0.03f), new Vector2(0.38f, 0.09f), material, UiKit.NavyLighter, 0.24f);
            ClearButton.Activated += _ => PressClear();
        }
    }
}
