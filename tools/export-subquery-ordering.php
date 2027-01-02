<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['subquery-ordering'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original ordering tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned ordering runtime changed: '.$path);
// DatabaseQueryBuilderTest::testOrderBySubQueries, executed with SQLite-compatible data and expressions.
class OrderingUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class OrderingLogin extends Illuminate\Database\Eloquent\Model {protected $table='logins';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('create table logins (id integer primary key, user_id integer, created_at text, active integer)');
$db->table('users')->insert([['id'=>1],['id'=>2],['id'=>3],['id'=>4]]);
$db->table('logins')->insert([['id'=>1,'user_id'=>1,'created_at'=>'2020-01-01','active'=>1],['id'=>2,'user_id'=>1,'created_at'=>'2023-01-01','active'=>0],['id'=>3,'user_id'=>2,'created_at'=>'2021-01-01','active'=>1],['id'=>4,'user_id'=>3,'created_at'=>'2022-01-01','active'=>1]]);
$cases=[];
foreach(['raw','model'] as $kind)foreach(['builder','callback','model'] as $sourceKind)foreach(['latest','active','nested'] as $shape)foreach(['asc','desc','helper-desc'] as $direction)foreach([0,1,2] as $minimum){
    $query=$kind==='raw'?$db->table('users'):OrderingUser::query();$query->where('users.id','>',$minimum);
    $configure=static function($source) use($db,$shape){
        if($shape==='nested')$source->fromSub($db->table('logins')->where('active',1),'logins');else $source->from('logins');
        $source->select('created_at')->whereColumn('user_id','users.id');
        if($shape==='active')$source->where('active',1);
        $source->orderBy('created_at','desc')->limit(1);
    };
    if($sourceKind==='callback')$source=$configure;
    else {$source=$sourceKind==='model'?OrderingLogin::query():$db->query();$configure($source);}
    if($direction==='helper-desc')$query->orderByDesc($source);else $query->orderBy($source,$direction);
    $query->orderBy('users.id');
    $cases[]=['kind'=>$kind,'sourceKind'=>$sourceKind,'shape'=>$shape,'direction'=>$direction,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->pluck('users.id')->all(),'count'=>($kind==='model'?$query->toBase():$query)->getCountForPagination()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
