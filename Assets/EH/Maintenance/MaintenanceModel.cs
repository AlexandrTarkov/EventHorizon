using System;
using System.Collections.Generic;

namespace EventHorizon.Maintenance
{
    [Serializable]
    public class CircuitDefinition
    {
        public string id;
        public string label;
        public float voltage;
        public bool continuity;
        public bool faulty;
    }

    [Serializable]
    public class MaintenanceDefinition
    {
        public string id;
        public string title;
        public CircuitDefinition[] circuits;
        public int fullCapacity;
        public int bypassCapacity;
        public int anomalyLoss;
        public int minLife;
        public int minCooling;
        public int initialMaxCooling;
        public int emergencyMinCooling;
        public int comfortableLife;
        public int scienceGoal;
    }

    [Serializable]
    public class MaintenanceSnapshot
    {
        public string[] measuredIds;
        public bool faultConfirmed;
        public bool fuseTaken;
        public bool physicalRepairDone;
        public bool normalCommitted;
        public bool anomaly;
        public bool emergencyResolved;
        public int fuses;
        public int repairMode;
        public int life;
        public int science;
        public int cooling;
        public int appliedLife;
        public int appliedScience;
        public int appliedCooling;
        public int revision;
    }

    public class ActionResult
    {
        public bool Success;
        public string Message;

        public ActionResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }

        public static ActionResult Ok(string msg) => new ActionResult(true, msg);
        public static ActionResult Fail(string msg) => new ActionResult(false, msg);
    }

    public class MaintenanceModel
    {
        private readonly MaintenanceDefinition _def;
        private readonly HashSet<string> _validCircuitIds;
        private readonly string _faultyId;

        private bool _fuseTaken;
        private bool _faultConfirmed;
        private bool _physicalRepairDone;
        private bool _normalCommitted;
        private bool _anomaly;
        private bool _emergencyResolved;
        private int _fuses;
        private int _repairMode;
        private int _life;
        private int _science;
        private int _cooling;
        private int _appliedLife;
        private int _appliedScience;
        private int _appliedCooling;
        private int _revision;
        private readonly HashSet<string> _measuredIds;

        public MaintenanceModel(MaintenanceDefinition definition, MaintenanceSnapshot snapshot = null)
        {
            if (definition == null) throw new ArgumentException("Definition is null");
            ValidateDefinition(definition);

            _def = CloneDefinition(definition);
            _validCircuitIds = new HashSet<string>();
            _faultyId = null;
            foreach (var c in _def.circuits)
            {
                _validCircuitIds.Add(c.id);
                if (c.faulty) _faultyId = c.id;
            }

            _measuredIds = new HashSet<string>();

            if (snapshot != null)
            {
                if (snapshot.measuredIds != null)
                {
                    foreach (var id in snapshot.measuredIds)
                    {
                        if (id != null && _validCircuitIds.Contains(id))
                            _measuredIds.Add(id);
                    }
                }

                _fuseTaken = snapshot.fuseTaken;
                _faultConfirmed = snapshot.faultConfirmed;
                _physicalRepairDone = snapshot.physicalRepairDone;
                _normalCommitted = snapshot.normalCommitted;
                _anomaly = snapshot.anomaly;
                _emergencyResolved = snapshot.emergencyResolved;
                _fuses = snapshot.fuses;
                _repairMode = snapshot.repairMode;
                _life = snapshot.life;
                _science = snapshot.science;
                _cooling = snapshot.cooling;
                _appliedLife = snapshot.appliedLife;
                _appliedScience = snapshot.appliedScience;
                _appliedCooling = snapshot.appliedCooling;
                _revision = snapshot.revision;
                ValidateSnapshot();
            }
        }

        public int Capacity
        {
            get
            {
                int baseCap = _repairMode == 1 ? _def.fullCapacity : (_repairMode == 2 ? _def.bypassCapacity : 0);
                if (_anomaly) baseCap -= _def.anomalyLoss;
                return Math.Max(0, baseCap);
            }
        }

        public int MaxCooling
        {
            get
            {
                return _anomaly ? 3 : _def.initialMaxCooling;
            }
        }

        public string PlanError
        {
            get
            {
                if (!_physicalRepairDone) return "Не выполнено физическое восстановление";
                if (_life < _def.minLife) return "Жизнеобеспечение ниже минимума";
                int phaseMin = _anomaly ? _def.emergencyMinCooling : _def.minCooling;
                if (_cooling < phaseMin) return "Охлаждение ниже минимума фазы";
                if (_cooling > MaxCooling) return "Охлаждение выше максимума";
                if (_life < 0 || _science < 0 || _cooling < 0 || _life > 3 || _science > 3 || _cooling > 3) return "Значения вне диапазона 0..3";
                if (_life + _science + _cooling > Capacity) return "Сумма превышает ёмкость";
                return null;
            }
        }

        public bool CanCommit => !_emergencyResolved && PlanError == null;

        public bool CrewComfort => _appliedLife >= _def.comfortableLife;
        public bool DataPreserved => _appliedScience >= _def.scienceGoal;

        public string OutcomeId
        {
            get
            {
                if (!_emergencyResolved) return "pending";
                if (DataPreserved && CrewComfort) return "balanced";
                if (DataPreserved) return "research";
                if (CrewComfort) return "crew";
                return "minimum";
            }
        }

        public MaintenanceSnapshot Capture()
        {
            var snap = new MaintenanceSnapshot
            {
                measuredIds = new List<string>(_measuredIds).ToArray(),
                faultConfirmed = _faultConfirmed,
                fuseTaken = _fuseTaken,
                physicalRepairDone = _physicalRepairDone,
                normalCommitted = _normalCommitted,
                anomaly = _anomaly,
                emergencyResolved = _emergencyResolved,
                fuses = _fuses,
                repairMode = _repairMode,
                life = _life,
                science = _science,
                cooling = _cooling,
                appliedLife = _appliedLife,
                appliedScience = _appliedScience,
                appliedCooling = _appliedCooling,
                revision = _revision
            };
            return snap;
        }

        public ActionResult CollectFuse()
        {
            if (_emergencyResolved) return ActionResult.Fail("Смена уже завершена");
            if (_fuseTaken) return ActionResult.Fail("Запасной предохранитель уже взят");
            _fuseTaken = true;
            _fuses = 1;
            return ActionResult.Ok("Предохранитель помещён в сумку с инструментами");
        }

        public ActionResult Measure(string id)
        {
            if (id == null || !_validCircuitIds.Contains(id))
                return ActionResult.Fail("Неизвестная цепь");
            if (_measuredIds.Contains(id))
                return ActionResult.Fail("Цепь уже измерена");
            _measuredIds.Add(id);
            return ActionResult.Ok("Цепь измерена");
        }

        public ActionResult ConfirmFault(string id)
        {
            if (_faultConfirmed) return ActionResult.Fail("Авария уже подтверждена");
            if (!_measuredIds.Contains(id))
                return ActionResult.Fail("Цепь не измерена");
            if (_measuredIds.Count < 2)
                return ActionResult.Fail("Нужно измерить минимум 2 цепи");
            if (id != _faultyId)
                return ActionResult.Fail("Выбрана не та цепь. Попробуйте другую.");
            _faultConfirmed = true;
            return ActionResult.Ok("Авария подтверждена");
        }

        public ActionResult SelectRepair(int mode, bool hasWrench)
        {
            if (_emergencyResolved) return ActionResult.Fail("Смена уже завершена");
            if (!_faultConfirmed) return ActionResult.Fail("Сначала подтвердите аварию");
            if (mode < 1 || mode > 2) return ActionResult.Fail("Неверный режим ремонта");
            if (mode == _repairMode) return ActionResult.Fail("Режим уже выбран");
            if (_repairMode == 1) return ActionResult.Fail("Исправный предохранитель не нужно заменять обходом");
            if (!hasWrench) return ActionResult.Fail("Возьмите гаечный ключ в руку");

            if (mode == 1)
            {
                if (_fuses < 1) return ActionResult.Fail("Нужен запасной предохранитель из шкафчика");
                _fuses--;
            }

            _repairMode = mode;
            return ActionResult.Ok("Режим ремонта выбран");
        }

        public ActionResult CompletePhysicalRepair()
        {
            if (_physicalRepairDone) return ActionResult.Ok("Физическое восстановление уже выполнено");
            if (_repairMode == 0) return ActionResult.Fail("Сначала выберите режим ремонта");
            _physicalRepairDone = true;
            return ActionResult.Ok("Физическое восстановление выполнено");
        }

        public ActionResult SetAllocation(int life, int science, int cooling)
        {
            if (_emergencyResolved) return ActionResult.Fail("План уже зафиксирован");
            if (life < 0 || life > 3 || science < 0 || science > 3 || cooling < 0 || cooling > 3)
                return ActionResult.Fail("Значения вне диапазона 0..3");
            if (cooling > MaxCooling)
                return ActionResult.Fail("Охлаждение выше максимума");
            _life = life;
            _science = science;
            _cooling = cooling;
            return ActionResult.Ok("Черновик плана обновлён");
        }

        public ActionResult CommitPlan()
        {
            string err = PlanError;
            if (err != null) return ActionResult.Fail(err);
            if (_emergencyResolved) return ActionResult.Fail("План уже зафиксирован");

            _appliedLife = _life;
            _appliedScience = _science;
            _appliedCooling = _cooling;
            _revision++;

            if (!_anomaly)
                _normalCommitted = true;
            else
                _emergencyResolved = true;

            return ActionResult.Ok("План зафиксирован");
        }

        public ActionResult StartAnomaly()
        {
            if (!_normalCommitted) return ActionResult.Fail("Сначала зафиксируйте обычный план");
            if (_anomaly) return ActionResult.Fail("Аномалия уже активна");
            _anomaly = true;
            return ActionResult.Ok("Аномалия активирована");
        }

        private static void ValidateDefinition(MaintenanceDefinition def)
        {
            if(string.IsNullOrWhiteSpace(def.id)||string.IsNullOrWhiteSpace(def.title)) throw new ArgumentException("Не заданы id или title схемы");
            if (def.circuits == null || def.circuits.Length < 2 || def.circuits.Length > 8)
                throw new ArgumentException("Цепей должно быть от 2 до 8");

            var ids = new HashSet<string>();
            int faultyCount = 0;
            foreach (var c in def.circuits)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.id) || string.IsNullOrWhiteSpace(c.label)) throw new ArgumentException("Не заданы id или label цепи");
                if(c.label.Length>36||c.id.Length>48)throw new ArgumentException("Слишком длинные id или label цепи");
                if(c.faulty==c.continuity)throw new ArgumentException("Неисправная цепь должна быть разомкнута, исправная — замкнута");
                if (!ids.Add(c.id)) throw new ArgumentException("Дублирующийся ID цепи");
                if (float.IsNaN(c.voltage) || float.IsInfinity(c.voltage) || c.voltage < 0 || c.voltage > 300)
                    throw new ArgumentException("Напряжение вне диапазона 0..300");
                if (c.faulty) faultyCount++;
            }
            if (faultyCount != 1) throw new ArgumentException("Должна быть ровно 1 неисправная цепь");

            if (def.fullCapacity < 3 || def.fullCapacity > 12) throw new ArgumentException("Полная ёмкость вне диапазона 3..12");
            if (def.bypassCapacity < 3 || def.bypassCapacity > 12) throw new ArgumentException("Ёмкость обхода вне диапазона 3..12");
            if (def.fullCapacity < def.bypassCapacity) throw new ArgumentException("Полная ёмкость должна быть >= обхода");
            if (def.anomalyLoss < 1 || def.anomalyLoss > 4) throw new ArgumentException("Потеря при аномалии вне диапазона 1..4");
            if (def.bypassCapacity - def.anomalyLoss < def.minLife + def.emergencyMinCooling)
                throw new ArgumentException("Обход минус потеря должен покрывать минимумы");
            if (def.minLife < 1 || def.minLife > 3) throw new ArgumentException("Минимальное жизнеобеспечение должно быть от 1 до 3");
            if(def.minCooling<0||def.initialMaxCooling>3||def.emergencyMinCooling>3) throw new ArgumentException("Охлаждение должно быть от 0 до 3");
            if (def.emergencyMinCooling <= def.initialMaxCooling) throw new ArgumentException("Экстренное охлаждение должно быть > начального максимума");
            if (def.initialMaxCooling < def.minCooling) throw new ArgumentException("Начальное максимум охлаждения должно быть >= минимума");
            if (def.comfortableLife < def.minLife || def.comfortableLife > 3) throw new ArgumentException("Комфортное жизнеобеспечение вне допустимого диапазона");
            if (def.scienceGoal < 0 || def.scienceGoal > 3) throw new ArgumentException("Цель науки вне диапазона 0..3");
        }

        void ValidateSnapshot()
        {
            if(_fuses<0||_fuses>1||(_fuses>0&&!_fuseTaken)||_repairMode<0||_repairMode>2||_revision<0||_revision>10000)
                throw new ArgumentException("Некорректные ресурсы или версия плана в сохранении");
            foreach(int value in new[]{_life,_science,_cooling,_appliedLife,_appliedScience,_appliedCooling})
                if(value<0||value>3) throw new ArgumentException("Распределение в сохранении выходит за диапазон 0..3");
            if(_cooling>MaxCooling||(_faultConfirmed&&(_measuredIds.Count<2||!_measuredIds.Contains(_faultyId)))
                ||(_repairMode>0&&!_faultConfirmed)||(_physicalRepairDone&&_repairMode==0)
                ||(_repairMode==1&&(!_fuseTaken||_fuses!=0))||(_normalCommitted&&(!_physicalRepairDone||_revision==0))
                ||(_anomaly&&!_normalCommitted)||(_emergencyResolved&&(!_anomaly||!_normalCommitted)))
                throw new ArgumentException("Несогласованное состояние ремонта в сохранении");
            if(_normalCommitted) {
                int minimum=_emergencyResolved?_def.emergencyMinCooling:_def.minCooling;
                int limit=(_repairMode==1?_def.fullCapacity:_def.bypassCapacity)-(_emergencyResolved?_def.anomalyLoss:0);
                if(_appliedLife<_def.minLife||_appliedCooling<minimum||_appliedLife+_appliedScience+_appliedCooling>limit)
                    throw new ArgumentException("Зафиксированный план в сохранении недопустим");
            }
            if(_emergencyResolved&&(_life!=_appliedLife||_science!=_appliedScience||_cooling!=_appliedCooling))
                throw new ArgumentException("Итоговый план не совпадает с применённым");
        }

        private static MaintenanceDefinition CloneDefinition(MaintenanceDefinition src)
        {
            var clone = new MaintenanceDefinition
            {
                id = src.id,
                title = src.title,
                fullCapacity = src.fullCapacity,
                bypassCapacity = src.bypassCapacity,
                anomalyLoss = src.anomalyLoss,
                minLife = src.minLife,
                minCooling = src.minCooling,
                initialMaxCooling = src.initialMaxCooling,
                emergencyMinCooling = src.emergencyMinCooling,
                comfortableLife = src.comfortableLife,
                scienceGoal = src.scienceGoal
            };
            if (src.circuits != null)
            {
                clone.circuits = new CircuitDefinition[src.circuits.Length];
                for (int i = 0; i < src.circuits.Length; i++)
                {
                    var c = src.circuits[i];
                    clone.circuits[i] = new CircuitDefinition
                    {
                        id = c.id,
                        label = c.label,
                        voltage = c.voltage,
                        continuity = c.continuity,
                        faulty = c.faulty
                    };
                }
            }
            return clone;
        }
    }
}
