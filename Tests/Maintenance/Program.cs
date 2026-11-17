using System.Text.Json;
using EventHorizon.Maintenance;

int checks=0;
void Check(bool value,string name){checks++;if(!value)throw new Exception(name);}
void Reject(Action action,string name){try{action();throw new Exception("Accepted: "+name);}catch(ArgumentException){checks++;}}
MaintenanceDefinition Config()=>new(){id="shift1",title="Station",fullCapacity=7,bypassCapacity=5,anomalyLoss=2,minLife=1,minCooling=1,initialMaxCooling=1,emergencyMinCooling=2,comfortableLife=2,scienceGoal=2,circuits=new[]{new CircuitDefinition{id="a",label="Healthy",voltage=24,continuity=true},new CircuitDefinition{id="b",label="Fault",voltage=0,faulty=true},new CircuitDefinition{id="c",label="Healthy2",voltage=24,continuity=true}}};
MaintenanceModel Diagnosed(){var m=new MaintenanceModel(Config());m.Measure("a");m.Measure("b");m.ConfirmFault("b");return m;}
MaintenanceModel Full(){var m=Diagnosed();m.CollectFuse();m.SelectRepair(1,true);m.CompletePhysicalRepair();return m;}
void FirstPlan(MaintenanceModel m){Check(m.SetAllocation(2,2,1).Success,"initial draft");Check(m.CommitPlan().Success,"initial commit");}

var config=Config();config.circuits[0]=null;Reject(()=>new MaintenanceModel(config),"null circuit");
config=Config();config.circuits[0].voltage=float.NaN;Reject(()=>new MaintenanceModel(config),"nonfinite voltage");
config=Config();config.circuits[0].id="b";Reject(()=>new MaintenanceModel(config),"duplicate ID");
config=Config();config.circuits[0].faulty=true;Reject(()=>new MaintenanceModel(config),"two faults");
config=Config();config.minLife=4;Reject(()=>new MaintenanceModel(config),"impossible life minimum");
config=Config();config.emergencyMinCooling=1;Reject(()=>new MaintenanceModel(config),"anomaly cannot invalidate cooling");
config=Config();config.bypassCapacity=4;Reject(()=>new MaintenanceModel(config),"bypass impossible after anomaly");

var model=new MaintenanceModel(Config());
Check(!model.Measure("missing").Success&&model.Capture().measuredIds.Length==0,"unknown circuit no mutation");
Check(model.Measure("a").Success&&!model.Measure("a").Success&&model.Capture().measuredIds.Length==1,"repeat measurement cannot farm");
Check(!model.ConfirmFault("a").Success&&!model.Capture().faultConfirmed,"insufficient measurement");
model.Measure("b");Check(!model.ConfirmFault("a").Success&&!model.Capture().faultConfirmed,"wrong diagnosis no progress");
Check(model.ConfirmFault("b").Success,"correct diagnosis");
Check(!model.SelectRepair(2,false).Success&&model.Capture().repairMode==0,"bypass needs wrench");
Check(!model.SelectRepair(1,true).Success&&model.Capture().fuses==0,"full repair needs fuse");
Check(model.CollectFuse().Success&&!model.CollectFuse().Success&&model.Capture().fuses==1,"one supply issue only");
Check(model.SelectRepair(1,true).Success&&model.Capture().fuses==0&&model.Capture().repairMode==1,"full consumes exactly one fuse");
Check(!model.SelectRepair(1,true).Success&&!model.SelectRepair(2,true).Success&&model.Capture().fuses==0,"no duplicate consume or downgrade");
Check(model.Capture().repairMode==1,"rejected strategy changes preserve selected mode");
model.SetAllocation(2,2,1);Check(!model.CommitPlan().Success&&model.Capture().revision==0,"physical work is required");
Check(model.CompletePhysicalRepair().Success&&model.CompletePhysicalRepair().Success,"physical completion idempotent");
FirstPlan(model);Check(model.OutcomeId=="pending","normal plan is not final outcome");
model.SetAllocation(3,0,1);Check(model.DataPreserved,"draft does not replace applied research allocation");
Check(model.Capture().appliedLife==2&&model.Capture().appliedScience==2&&model.Capture().appliedCooling==1,"draft preserves every applied allocation");
Check(model.StartAnomaly().Success&&!model.StartAnomaly().Success&&model.Capacity==5,"anomaly reduces capacity once");
Check(!model.CanCommit&&model.PlanError!=null,"conditions invalidate previous plan");
Check(!model.SetAllocation(-1,2,2).Success&&model.Capture().life==3,"negative input rejected without mutation");
Check(model.SetAllocation(1,2,2).Success&&model.CommitPlan().Success&&model.OutcomeId=="research","research outcome");
Check(!model.CanCommit&&!model.SetAllocation(2,1,2).Success&&!model.SelectRepair(2,true).Success,"closed shift cannot change result");
Check(model.Capture().life==1&&model.Capture().science==2&&model.Capture().cooling==2&&model.Capture().repairMode==1,"closed shift rejects commands without mutation");

var crew=Full();FirstPlan(crew);crew.StartAnomaly();crew.SetAllocation(2,1,2);crew.CommitPlan();Check(crew.OutcomeId=="crew"&&!crew.DataPreserved,"crew outcome differs");
var bypass=Diagnosed();bypass.SelectRepair(2,true);bypass.CompletePhysicalRepair();FirstPlan(bypass);bypass.StartAnomaly();bypass.SetAllocation(1,0,2);bypass.CommitPlan();Check(bypass.Capacity==3&&bypass.OutcomeId=="minimum","bypass still has valid safe ending");
var upgrade=Diagnosed();upgrade.SelectRepair(2,true);upgrade.CompletePhysicalRepair();FirstPlan(upgrade);upgrade.StartAnomaly();upgrade.CollectFuse();Check(upgrade.SelectRepair(1,true).Success&&upgrade.Capture().repairMode==1&&upgrade.Capacity==5&&upgrade.Capture().physicalRepairDone,"late upgrade applies mode and preserves work");
upgrade.SetAllocation(1,2,2);Check(upgrade.CommitPlan().Success,"upgraded emergency plan works");

var saved=model.Capture();var restored=new MaintenanceModel(Config(),saved);Check(restored.OutcomeId=="research"&&restored.Capture().revision==2,"snapshot restores final result");
saved.measuredIds[0]="missing";Check(model.Capture().measuredIds.All(x=>x!="missing"),"capture is defensive");
config=Config();var privateConfig=new MaintenanceModel(config);config.fullCapacity=12;privateConfig.Measure("a");privateConfig.Measure("b");privateConfig.ConfirmFault("b");privateConfig.CollectFuse();privateConfig.SelectRepair(1,true);Check(privateConfig.Capacity==7,"definition is defensive");
var incomplete=Full();FirstPlan(incomplete);incomplete.StartAnomaly();var continued=new MaintenanceModel(Config(),incomplete.Capture());Check(continued.Capture().anomaly&&!continued.CanCommit,"pending replanning survives save");
var invalid=model.Capture();invalid.fuses=-1;Reject(()=>new MaintenanceModel(Config(),invalid),"negative stored resource");
invalid=model.Capture();invalid.appliedScience=0;Reject(()=>new MaintenanceModel(Config(),invalid),"result differs from applied plan");
invalid=new(){physicalRepairDone=true,measuredIds=Array.Empty<string>()};Reject(()=>new MaintenanceModel(Config(),invalid),"repair without selected strategy");

var extended=Config();extended.circuits=extended.circuits.Append(new CircuitDefinition{id="comms",label="Communications reserve",voltage=24,continuity=true}).ToArray();
var extra=new MaintenanceModel(extended,model.Capture());Check(extra.Measure("comms").Success&&extra.OutcomeId=="research","data-only extra circuit loads without code changes");
Console.WriteLine($"PASS: {checks} maintenance checks");
