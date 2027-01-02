<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['direct-aggregates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testAggregateFunctions, testAggregateResetFollowedByGet,
// testUnionAggregate, testHavingAggregate, testPreservedAreAppliedByToSql.
class AggregateUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key,score integer,bonus integer)');$db->statement('insert into users values (1,1,2),(2,2,2),(3,3,1),(4,null,2),(5,4,null)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['count','sum','avg','average','min','max'] as $function)foreach(['plain','empty','distinct','grouped','having','union','callback'] as $shape)foreach(['string','expression','condition'] as $operand){
    $query=$kind==='raw'?$db->table('users'):AggregateUser::query();$query->select('id','score','bonus')->where('id','>',0);
    if($shape==='empty')$query->where('id','<',0);
    if($shape==='distinct')$query->distinct();
    if($shape==='grouped')$query->groupBy('bonus')->orderBy('bonus');
    if($shape==='having')$query->groupBy('bonus')->having('bonus','>',0)->orderBy('bonus');
    if($shape==='union')$query->where('id','<=',2)->unionAll($db->table('users')->select('id','score','bonus')->where('id','>',2));
    $calls=0;if($shape==='callback')$query->beforeQuery(function($q)use(&$calls){$calls++;$q->where('score','>=',2);});
    $column=match($operand){'string'=>'score','expression'=>$db->raw('coalesce(score, 0) + 1'),'condition'=>$db->raw('score is not null')};
    $db->enableQueryLog();$db->flushQueryLog();$result=$query->$function($column);$log=$db->getQueryLog();
    $raw=$kind==='raw'?$query:$query->getQuery();
    $cases[]=['kind'=>$kind,'function'=>$function,'shape'=>$shape,'operand'=>$operand,'result'=>$result,'sql'=>$log[0]['query'],'bindings'=>$log[0]['bindings'],'calls'=>$calls,'pending'=>count($raw->beforeQueryCallbacks)];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
