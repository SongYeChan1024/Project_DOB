// 슬롯별 JSON을 같은 디렉터리의 임시 파일에 완전히 쓴 후 교체한다. 손상된 원본은 직전 백업으로 읽는다.
// 정산은 쓰기 잠금 안에서 저장 일차를 다시 읽고, 아직 처리하지 않은 방문일의 지급 후 상태만 기록한다.
// 스냅샷에는 양념·던전 재료 재고, 다음 아침의 미처리 귀환 보고, 전날 방문 호감과 입소문 추가 인원, 손님 명부와 일차 시드, 층 진행이 함께 들어간다 (FirstServiceSaveData).
// 스키마 11부터 어제 번 금화·찾은 단서·얻은 적 있는 재료·가진 좌석 수·가진 소품도 함께 들어간다. 정산은 그날 수입을 다음 일차의 어제 번 금화로 쓴다.
// 스키마 12부터 화덕 단계·양념 칸 수도 함께 들어간다. 범위 검사 기준(SO_Kitchen)은 만들 때 한 번 읽는다 (김언호 2026-12-02).
// 스키마 13부터 수동 저장 진행에 누른 시점의 좌석 수·소품이 들어간다. 진행 좌석 검사 기준(SO_SeatUpgrades)도 만들 때 한 번 읽는다 (김언호 2026-12-02, #95).
// 슬롯은 자동 1개 + 수동 N개(SO_Save, 3칸)다 (2026-11-29). 자동 저장·정산은 자동 슬롯만 쓰고, 수동 번호를 받은 저장만 그 수동 슬롯을 쓴다.
// 이어하기(TryLoadLatest)는 자동과 모든 수동 슬롯 중 저장 시각이 가장 늦은 것을 고른다(같으면 수동 우선). 데모 완료 슬롯은 고르지 않는다.
// SO_Save가 없거나 값이 잘못되면 수동 슬롯은 1개(이전 동작)로 본다.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Xml;
using DOB.Define;

namespace DOB.Systems
{
    public sealed class FirstServiceSaveStore
    {
        private static readonly object WriteGate = new object();
        private readonly string directory;
        // 저장 슬롯의 양념 id 검사 기준. 병렬 정산이 다른 스레드에서 읽어도 되도록 만들 때 한 번 읽는다.
        private readonly ICollection<string> knownSpices;
        private readonly ICollection<string> knownRecipes;
        private readonly UpgradeLimits? upgradeLimits;
        private readonly SeatLimits? seatLimits;

        /// <summary>수동 슬롯 수(1번부터 이 번호까지). 만들 때 SO_Save에서 한 번 읽는다.</summary>
        public int ManualSlotCount { get; }

        /// <summary>프리뷰 전용 저장 경로를 호출자가 정한다. 슬롯을 찾아보기만 할 때는 폴더를 만들지 않는다.</summary>
        public FirstServiceSaveStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("저장 경로가 필요합니다.", nameof(directory));
            this.directory = Path.GetFullPath(directory);
            knownSpices = FirstServiceSaveData.LoadKnownSpices();
            knownRecipes = FirstServiceSaveData.LoadKnownRecipes();
            upgradeLimits = FirstServiceSaveData.LoadUpgradeLimits();
            seatLimits = FirstServiceSaveData.LoadSeatLimits();
            var rules = SaveRules.Load();
            ManualSlotCount = rules && rules.Validate() == null ? rules.ManualSlotCount : 1;
        }

        /// <summary>그 슬롯을 읽는다. 수동 슬롯이면 manualIndex(1 ~ ManualSlotCount)번을 읽고, 범위 밖 번호는 false다.</summary>
        public bool TryLoad(FirstServiceSaveSlot slot, out FirstServiceSaveData data, int manualIndex = 1)
        {
            data = null;
            if (slot == FirstServiceSaveSlot.Manual && !IsManualIndex(manualIndex)) return false;
            string path = SlotPath(slot, manualIndex);
            return TryRead(path, slot, manualIndex, out data) || TryRead(path + ".bak", slot, manualIndex, out data);
        }

        /// <summary>자동·모든 수동 슬롯 중 최신(같은 시각이면 수동). 데모 완료 슬롯은 고르지 않는다(타이틀이 따로 보인다).</summary>
        public bool TryLoadLatest(out FirstServiceSaveData data)
        {
            TryLoad(FirstServiceSaveSlot.Auto, out data);
            for (int index = 1; index <= ManualSlotCount; index++)
                if (TryLoad(FirstServiceSaveSlot.Manual, out var manual, index) && (data == null || manual.SavedAtUtc >= data.SavedAtUtc))
                    data = manual;
            return data != null;
        }

        /// <summary>일차 시작 스냅샷을 쓴다. 재료·미처리 귀환 보고·전날 방문 호감을 생략하면 비어 있는 것으로,
        /// 입소문 추가 인원을 생략하면 0으로 저장한다. unlockedRecipes는 열린 레시피 id다. progress를 주면 수동 저장을 누른 시점의 진행을 함께 쓴다.
        /// manualIndex는 수동 슬롯 번호(1 ~ ManualSlotCount)이며, 다른 슬롯이면 무시한다.
        /// yesterdayIncome·clues·seenMaterials·seats·props는 스키마 11 칸이며 생략하면 없음·빈 목록으로 쓴다. hearth·spiceSlots는 스키마 12 칸이며 생략하면 없음으로 쓴다. tasteNotes는 스키마 16 칸(저장한 순간의 입맛 짐작)이며 생략하면 빈 메모다.</summary>
        public FirstServiceSaveData SavePreparation(FirstServiceSaveSlot slot, int day, int gold, IEnumerable<MaterialCount> spices,
            IEnumerable<MaterialCount> materials = null, IEnumerable<VisitResult> pendingReports = null,
            IEnumerable<VisitAffinity> visitAffinities = null, int wordOfMouthBonus = 0,
            IEnumerable<GuestRecord> guests = null, int? daySeed = null, DayProgress progress = null, FloorProgressState floors = null,
            IEnumerable<string> unlockedRecipes = null, int? burners = null, int manualIndex = 1, IEnumerable<GuestbookProgress> guestbook = null,
            int? yesterdayIncome = null, IEnumerable<ClueRecord> clues = null, IEnumerable<string> seenMaterials = null, int? seats = null,
            IEnumerable<string> props = null, int? hearth = null, int? spiceSlots = null, IEnumerable<TasteNote> tasteNotes = null)
        {
            if (slot == FirstServiceSaveSlot.Manual && !IsManualIndex(manualIndex)) throw new ArgumentOutOfRangeException(nameof(manualIndex));
            lock (WriteGate)
            using (LockDirectory())
                return Write(slot, manualIndex, day, gold, spices, materials, pendingReports, visitAffinities, wordOfMouthBonus, guests, daySeed, progress, floors, unlockedRecipes, burners, guestbook,
                    yesterdayIncome, clues, seenMaterials, seats, props, hearth, spiceSlots, tasteNotes);
        }

        /// <summary>수입 대신 지급이 끝난 절대 잔액·재고와 그날의 방문 결과·방문 호감, 다음 영업의 입소문 추가 인원을 받아
        /// 다음 일차 시작으로 쓴다. 같은 날의 두 번째 호출은 기존 저장본을 반환한다.
        /// todaysIncome은 그날 서빙 수입이며 다음 일차의 어제 번 금화로 쓴다.</summary>
        public FirstServiceSaveData SettleDay(int completedDay, int goldAfterPayment, IEnumerable<MaterialCount> spicesAfterService,
            IEnumerable<MaterialCount> materialsAfterReports = null, IEnumerable<VisitResult> visitResults = null,
            IEnumerable<VisitAffinity> visitAffinities = null, int wordOfMouthBonus = 0,
            IEnumerable<GuestRecord> guests = null, int? daySeed = null, FloorProgressState floors = null,
            IEnumerable<string> unlockedRecipes = null, int? burners = null, IEnumerable<GuestbookProgress> guestbook = null,
            int? todaysIncome = null, IEnumerable<ClueRecord> clues = null, IEnumerable<string> seenMaterials = null, int? seats = null,
            IEnumerable<string> props = null, int? hearth = null, int? spiceSlots = null, IEnumerable<TasteNote> tasteNotes = null)
        {
            if (completedDay < 1 || completedDay == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(completedDay));
            lock (WriteGate)
            using (LockDirectory())
            {
                if (TryLoad(FirstServiceSaveSlot.Auto, out var previous) && previous.Day > completedDay)
                    return previous;
                return Write(FirstServiceSaveSlot.Auto, 1, completedDay + 1, goldAfterPayment, spicesAfterService,
                    materialsAfterReports, visitResults, visitAffinities, wordOfMouthBonus, guests, daySeed, null, floors, unlockedRecipes, burners, guestbook,
                    todaysIncome, clues, seenMaterials, seats, props, hearth, spiceSlots, tasteNotes);
            }
        }

        private string TutorialMarker => Path.Combine(directory, "tutorial-seen.json");

        /// <summary>이 프로필에서 첫 연습 영업을 한 번이라도 열었는지. 저장 슬롯 선택·삭제와 독립이다.</summary>
        public bool TutorialSeen
        {
            get
            {
                try { return bool.TryParse(File.ReadAllText(TutorialMarker), out bool seen) && seen; }
                catch (FileNotFoundException) { return false; }
                catch (DirectoryNotFoundException) { return false; }
            }
        }

        /// <summary>연습 식당과 영업 UI 준비가 끝난 뒤 기록한다. 정상 저장 파일은 열지 않는다.</summary>
        public void MarkTutorialSeen()
        {
            lock (WriteGate)
            using (LockDirectory())
            {
                if (TutorialSeen) return;
                string temp = TutorialMarker + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temp, "true");
                    ReplaceOrMove(temp, TutorialMarker, null);
                }
                finally { File.Delete(temp); }
            }
        }

        private bool IsManualIndex(int index) => index >= 1 && index <= ManualSlotCount;

        private FileStream LockDirectory()
        {
            Directory.CreateDirectory(directory);
            return new FileStream(Path.Combine(directory, "save.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }

        private string SlotPath(FirstServiceSaveSlot slot, int manualIndex) =>
            Path.Combine(directory, FirstServiceSaveData.SlotName(slot, manualIndex) + ".json");

        private bool TryRead(string path, FirstServiceSaveSlot slot, int manualIndex, out FirstServiceSaveData data)
        {
            data = null;
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var reader = new DataContractJsonSerializer(typeof(FirstServiceSaveData));
                    var candidate = (FirstServiceSaveData)reader.ReadObject(file);
                    if (candidate == null || !candidate.IsValidFor(slot, knownSpices, knownRecipes, manualIndex, upgradeLimits, seatLimits)) return false;
                    data = candidate;
                    return true;
                }
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch (SerializationException) { return false; }
            catch (XmlException) { return false; }
            // Unity의 Mono JSON 역직렬화기는 숫자·형식 오류를 리플렉션 예외 안에 전달하기도 한다.
            catch (TargetInvocationException ex) when (ex.GetBaseException() is FormatException ||
                ex.GetBaseException() is OverflowException || ex.GetBaseException() is XmlException ||
                ex.GetBaseException() is SerializationException) { return false; }
        }

        private FirstServiceSaveData Write(FirstServiceSaveSlot slot, int manualIndex, int day, int gold, IEnumerable<MaterialCount> spices,
            IEnumerable<MaterialCount> materials, IEnumerable<VisitResult> pendingReports,
            IEnumerable<VisitAffinity> visitAffinities, int wordOfMouthBonus, IEnumerable<GuestRecord> guests, int? daySeed,
            DayProgress progress, FloorProgressState floors, IEnumerable<string> unlockedRecipes, int? burners, IEnumerable<GuestbookProgress> guestbook,
            int? yesterdayIncome, IEnumerable<ClueRecord> clues, IEnumerable<string> seenMaterials, int? seats, IEnumerable<string> props,
            int? hearth, int? spiceSlots, IEnumerable<TasteNote> tasteNotes)
        {
            DateTime timestamp = DateTime.UtcNow;
            if (TryLoadLatest(out var latest) && timestamp <= latest.SavedAtUtc && latest.SavedAtUtc < DateTime.MaxValue)
                timestamp = latest.SavedAtUtc.AddTicks(1);
            var data = new FirstServiceSaveData(slot, day, gold, spices, timestamp, materials, pendingReports,
                visitAffinities, wordOfMouthBonus, guests, daySeed, progress, floors, unlockedRecipes, burners, knownSpices, knownRecipes, manualIndex, guestbook,
                yesterdayIncome, clues, seenMaterials, seats, props, hearth, spiceSlots, upgradeLimits, seatLimits, tasteNotes);
            string path = SlotPath(slot, manualIndex);
            string backup = path + ".bak";
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backupTemp = temp + ".bak";
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(FirstServiceSaveData)).WriteObject(file, data);
                    file.Flush(true);
                }

                bool primaryIsValid = TryRead(path, slot, manualIndex, out _);
                if (!primaryIsValid && !TryRead(backup, slot, manualIndex, out _))
                {
                    // 첫 저장도 복구할 수 있게 백업을 만든다. 손상된 원본으로 올바른 백업을 덮지 않는다.
                    File.Copy(temp, backupTemp);
                    ReplaceOrMove(backupTemp, backup, null);
                }
                ReplaceOrMove(temp, path, primaryIsValid ? backup : null);
                return data;
            }
            finally
            {
                File.Delete(temp);
                File.Delete(backupTemp);
            }
        }

        private static void ReplaceOrMove(string source, string destination, string backup)
        {
            if (File.Exists(destination))
                File.Replace(source, destination, backup);
            else
                File.Move(source, destination);
        }
    }
}
