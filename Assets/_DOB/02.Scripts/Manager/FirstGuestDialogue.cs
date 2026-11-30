// 손님 원고를 찾으면 응대 프리팹을 열고 수첩 메모를 복원한다. 버튼은 현재 방문 담당자에게 요청한다.
// 거절 사유는 대사창에 표시한다. 수락 또는 닫기 후 마지막 페이드가 끝나면 화면 인스턴스를 정리한다.
// 초상: 초상 목록(SO_GuestPortraitCatalog)에서 손님 이름이 같은 항목, 없으면 종족·직업이 같은 항목을 찾는다
//       (이기혁 2026-11-30, 무작위 손님). 둘 다 없으면 그림 없이 연다.
//       기본 초상 위에 컨디션 레이어를 겹친다. 💡 지침 레이어를 아래, 개인 취약점 레이어를 위에 둔다 (2026-11-27 추가, 기획 확인 전).
// 화면 데이터 (김언호 2026-11-29, 이슈 #64 8번):
//   방문 단서마다 → 대사면 키워드, 관찰이면 초상 단서로 옮긴다.
//   둘 다 cause = 단서를 만든 원인 id (수첩이 같은 원인끼리 묶는다). 옛 고정 손님 단서는 원인이 없어 비운다.
//   관찰 단서는 원인 데이터의 짧은 이름을 tagName으로 넘긴다. 비어 있으면 화면이 설명 문장을 쓴다.
//   목적지 글자는 방문의 층과 층 기준의 이름으로 만든다(「2층 곰팡이 동굴」, 이름이 없으면 「N층」, 이슈 #82 PR 4).
// 찾은 단서 저장 (스키마 11, 김언호 2026-11-30):
//   BeginDay(저장된 단서, 보관 요청) — 하루를 열 때(화면이 열리기 전) GameManager가 부른다. 수첩(NotebookRecord.Session)을 비우고
//     저장된 단서를 찾은 순서대로 다시 적는다. 도감은 Add가 다시 만든다. 보관 요청 함수를 기억한다.
//   방문 응대 화면을 열 때 화면의 ClueFound를 구독하고, 화면을 없앨 때(CancelDialogue) 푼다. 화면 인스턴스마다 한 번만 구독하므로
//     닫았다 다시 열거나 씬에 다시 들어와도 두 번 받지 않는다. 받은 단서는 그 방문의 손님 ID·종족·직업·층 이름과 함께 저장 형식으로 바꿔 넘긴다.
//   옛 고정 손님 원고(튜토리얼 경로)는 종족·직업이 따로 없어 저장하지 않는다.
using System;
using System.Collections.Generic;
using DOB.Define;
using DOB.Systems;
using DOB.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DOB.Manager
{
    /// <summary>공용 응대 프리팹의 입력과 첫 영업의 손님 방문을 이어 준다.</summary>
    public sealed class FirstGuestDialogue : MonoBehaviour
    {
        [SerializeField] private GuestDialogueView viewPrefab;
        [SerializeField] private GuestDialogueProfile[] guests = Array.Empty<GuestDialogueProfile>();

        private readonly Dictionary<string, int[]> memosByGuest = new Dictionary<string, int[]>();
        private GuestDialogueView activeView;
        private Image fadeOverlay;
        private GuestDialogueProfile legacyGuest;
        private GuestDialogueData display;
        private Func<string, string> requestFollow;
        private Func<string, string> requestSendHome;
        private GuestPortraitCatalog portraitCatalog;
        private Action<ClueRecord> recordClue;

        public string FirstGuestId => guests.Length > 0 && guests[0] ? guests[0].GuestId : null;
        public bool FirstGuestCanSendHome => guests.Length > 0 && guests[0] && guests[0].CanSendHome;
        public bool BlocksWorldInput => activeView != null;

        /// <summary>요청이 수락되면 빈 문자열 또는 null, 거절되면 표시할 이유를 반환하는 함수를 연결한다.</summary>
        public void BindActions(Func<string, string> follow, Func<string, string> sendHome)
        {
            requestFollow = follow;
            requestSendHome = sendHome;
        }

        /// <summary>하루를 열 때 수첩을 비우고 저장된 단서를 찾은 순서대로 다시 적은 뒤, 새로 찾은 단서를 넘길 함수를 기억한다. 화면이 열리기 전에 부른다.</summary>
        public void BeginDay(IEnumerable<ClueRecord> savedClues, Action<ClueRecord> record)
        {
            recordClue = record;
            NotebookRecord.ResetSession();
            if (savedClues == null)
                return;
            foreach (var clue in savedClues)
                NotebookRecord.Session.Add(clue.GuestId, new FoundClue
                {
                    key = clue.Key, tag = clue.Tag, risk = clue.Risk, delta = clue.Delta, cause = clue.Cause,
                    source = (ClueSource)clue.Source, recordTo = (ClueRecordTarget)clue.RecordTo
                }, clue.Race, clue.Job, clue.Floor);
        }

        public bool TryOpenGuest(string guestId)
        {
            if (!isActiveAndEnabled || BlocksWorldInput || !viewPrefab || string.IsNullOrEmpty(guestId))
                return false;

            legacyGuest = Array.Find(guests, guest => guest && guest.GuestId == guestId);
            if (!legacyGuest)
                return false;

            var data = BuildDisplayData(legacyGuest);
            // 튜토리얼 원고에는 취약점 · 지침 정보가 없어 기본 초상만 쓴다.
            SetPortrait(data, legacyGuest.GuestName, null, null, null, false);
            return Open(data);
        }

        public bool TryOpenVisit(GuestDialogueVisit visit, bool canSendHome)
        {
            if (!isActiveAndEnabled || BlocksWorldInput || !viewPrefab || visit == null)
                return false;
            var data = BuildDisplayData(visit);
            data.canSendHome = canSendHome;
            SetPortrait(data, visit.GuestName, visit.Race, visit.Job, visit.PersonalWeakness, visit.IsTired);
            return Open(data);
        }

        /// <summary>손님 이름, 없으면 종족·직업에 맞는 기본 초상과 겹칠 컨디션 레이어를 채운다. 목록에 없는 손님이면 그림 없이 둔다.</summary>
        private void SetPortrait(GuestDialogueData data, string guestName, string race, string job, string weakness, bool isTired)
        {
            if (!portraitCatalog)
                portraitCatalog = Resources.Load<GuestPortraitCatalog>(GuestPortraitCatalog.ResourceName);
            // 레이어는 기본 초상 위에서만 의미가 있으므로 기본 초상이 없으면 그림 없이 연다.
            if (!portraitCatalog || !portraitCatalog.Find(guestName, race, job, out var entry) || !entry.basePortrait)
                return;
            data.portrait = entry.basePortrait;
            var layers = new List<Sprite>();
            // 💡 지침을 아래, 개인 취약점을 위에 겹친다 (기획 확인 전).
            if (isTired) AddLayer(layers, entry, GuestPortraitCatalog.TiredCondition);
            AddLayer(layers, entry, weakness);
            data.portraitLayers = layers.ToArray();
        }

        private static void AddLayer(List<Sprite> layers, GuestPortraitCatalog.Entry entry, string condition)
        {
            var sprite = ConditionLayer(entry, condition);
            if (sprite) layers.Add(sprite);
        }

        private static Sprite ConditionLayer(GuestPortraitCatalog.Entry entry, string condition)
        {
            if (string.IsNullOrEmpty(condition) || entry.conditions == null)
                return null;
            foreach (var item in entry.conditions)
                if (item.condition == condition && item.sprite)
                    return item.sprite;
            return null;
        }

        private bool Open(GuestDialogueData data)
        {
            display = data;
            activeView = Instantiate(viewPrefab);
            SceneManager.MoveGameObjectToScene(activeView.gameObject, gameObject.scene);
            // PF_GuestDialogue가 직접 소유하는 페이드 이미지의 입력 차단 상태로 전환 종료를 확인한다.
            var overlay = activeView.transform.Find("FadeOverlay");
            if (!activeView.TryGetComponent<Canvas>(out var canvas) || !overlay || !overlay.TryGetComponent(out fadeOverlay))
            {
                Debug.LogError("[DOB] 응대 프리팹의 Canvas 및 FadeOverlay/Image 연결을 확인하세요.", this);
                CancelDialogue();
                return false;
            }
            canvas.sortingOrder = 200;

            activeView.FollowClicked += OnFollow;
            activeView.SendHomeConfirmed += OnSendHome;
            activeView.CloseClicked += activeView.Close;
            if (legacyGuest)
            {
                activeView.ClueClicked += OnClue;
                activeView.MemoChanged += OnMemo;
            }
            else
                activeView.ClueFound += OnClueFound;
            if (activeView.Open(display))
                return true;
            CancelDialogue();
            return false;
        }

        private void LateUpdate()
        {
            if (activeView && !activeView.IsOpen && !fadeOverlay.raycastTarget)
                CancelDialogue();
        }

        private void OnDisable() => CancelDialogue();

        public void CancelDialogue()
        {
            if (activeView)
            {
                activeView.FollowClicked -= OnFollow;
                activeView.SendHomeConfirmed -= OnSendHome;
                activeView.CloseClicked -= activeView.Close;
                activeView.ClueClicked -= OnClue;
                activeView.MemoChanged -= OnMemo;
                activeView.ClueFound -= OnClueFound;
                activeView.gameObject.SetActive(false);
                Destroy(activeView.gameObject);
            }
            activeView = null;
            legacyGuest = null;
            display = null;
            fadeOverlay = null;
        }

        private void OnFollow() => ApplyRequest(requestFollow);

        private void OnSendHome()
        {
            if (display.canSendHome)
                ApplyRequest(requestSendHome);
        }

        private void ApplyRequest(Func<string, string> request)
        {
            string reason = request == null ? "아직 요청을 처리할 수 없어요." : request(display.guestId);
            if (!activeView) return; // 수락 처리 중 방문이나 씬이 끝날 수 있다.
            if (string.IsNullOrEmpty(reason))
                activeView.Close();
            else
                activeView.ShowNotice(reason);
        }

        // 화면이 수첩에 처음 적은 단서만 알린다. 찾은 때의 종족·직업·층 이름을 함께 남겨 다시 불러와도 같은 도감에 적히게 한다.
        private void OnClueFound(FoundClue clue) => recordClue?.Invoke(new ClueRecord(display.guestId, display.race, display.job, display.destinationLabel,
            clue.key, clue.tag, clue.risk, clue.delta, clue.cause, (int)clue.source, (int)clue.recordTo));

        private void OnClue(string phrase) => activeView.ShowDictionaryEntry(phrase, legacyGuest.LookupClue(phrase));

        private void OnMemo(int axis, int memo)
        {
            var memos = memosByGuest[legacyGuest.GuestId];
            if (axis >= 0 && axis < memos.Length)
                memos[axis] = memo;
        }

        internal static GuestDialogueData BuildDisplayData(GuestDialogueVisit visit)
        {
            var keywords = new List<ClueKeywordData>();
            var markers = new List<ClueMarkerData>();
            foreach (var clue in visit.Clues)
            {
                var target = RecordTarget(clue.Condition);
                if (clue.Channel == DialogueClueChannel.Dialogue)
                    keywords.Add(new ClueKeywordData
                    {
                        key = clue.Key, cause = clue.CauseId, phrase = clue.Text, risk = clue.Axis, delta = clue.Delta, recordTo = target
                    });
                else if (clue.Channel == DialogueClueChannel.Observation)
                    markers.Add(new ClueMarkerData
                    {
                        key = clue.Key, cause = clue.CauseId, tagName = clue.TagName, description = clue.Text, risk = clue.Axis, delta = clue.Delta, recordTo = target,
                        position = PortraitPosition(clue.Condition)
                    });
            }
            return new GuestDialogueData
            {
                guestId = visit.GuestId, guestName = visit.GuestName, race = visit.Race, job = visit.Job,
                destinationLabel = DestinationLabel(visit.Floor),
                line = visit.Line, keywords = keywords.ToArray(), clues = markers.ToArray(),
                discover = visit.Discover, notebookRisk = visit.NotebookRisk, foundThisVisit = visit.IsDiscovered
            };
        }

        /// <summary>응대 화면의 목적지 글자. 층 기준(SO_FloorProgress)에 이름이 있으면 「N층 이름」, 없으면 「N층」.</summary>
        internal static string DestinationLabel(int floor)
        {
            var rules = FloorProgressRules.Load();
            string name = rules ? rules.NameOf(floor) : null;
            return string.IsNullOrEmpty(name) ? $"{floor}층" : $"{floor}층 {name}";
        }

        private static ClueRecordTarget RecordTarget(DialogueCondition condition)
        {
            switch (condition)
            {
                case DialogueCondition.Floor:
                case DialogueCondition.Event: return ClueRecordTarget.Floor;
                case DialogueCondition.Race: return ClueRecordTarget.Race;
                case DialogueCondition.Job: return ClueRecordTarget.Job;
                default: return ClueRecordTarget.None;
            }
        }

        // 문양·도구·자세·몸 상태는 서로 다른 영역에서 관찰한다.
        private static Vector2 PortraitPosition(DialogueCondition condition)
        {
            switch (condition)
            {
                case DialogueCondition.Race: return new Vector2(-85, 105);
                case DialogueCondition.Job: return new Vector2(120, -45);
                case DialogueCondition.Fatigue: return new Vector2(-120, -110);
                default: return new Vector2(60, 105);
            }
        }

        private GuestDialogueData BuildDisplayData(GuestDialogueProfile guest)
        {
            var data = new GuestDialogueData
            {
                guestId = guest.GuestId,
                guestName = guest.GuestName,
                raceJob = guest.RaceJob,
                destinationLabel = guest.DestinationLabel,
                line = guest.OrderLine,
                canSendHome = guest.CanSendHome,
                clues = new ClueMarkerData[guest.ObservationCount]
            };
            // 명부는 마감 정산 때만 늘어나므로 영업 중 기록이 있으면 재방문이다 (홍준우 시안 31)
            var record = UIManager.Relationship ? UIManager.Relationship.FindGuest(guest.GuestId) : null;
            if (record != null)
            {
                var rules = UIManager.Relationship.AffinityRules;
                data.returning = true;
                data.visitNumber = record.Visits + 1;
                data.affinity = record.Affinity;
                data.affinityRatio = rules && rules.AffinityCap > 0 ? record.Affinity / (float)rules.AffinityCap : 0f;
            }
            for (int i = 0; i < data.clues.Length; i++)
            {
                var clue = guest.GetObservation(i);
                data.clues[i] = new ClueMarkerData { description = clue.description, position = clue.position };
            }
            // 사전에서 표현의 뜻을 찾아도 미확인 위험 수치 여섯 칸은 '?'를 유지한다.
            if (memosByGuest.TryGetValue(guest.GuestId, out var memos))
                data.memos = memos;
            else
                memosByGuest.Add(guest.GuestId, data.memos);
            return data;
        }
    }
}
