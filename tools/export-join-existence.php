<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['join-existence'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);



// DatabaseQueryBuilderTest::testJoinsWithSubqueryCondition, testJoinsWithAdvancedSubqueryCondition.
class ExistenceUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class ExistenceType extends Illuminate\Database\Eloquent\Model {use Illuminate\Database\Eloquent\SoftDeletes;protected $table='types';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('insert into users values (1),(2),(3),(4)');$db->statement('create table profiles (id integer primary key,user_id integer,type_id integer)');$db->statement('insert into profiles values (1,1,1),(2,2,2),(3,3,3),(4,4,4)');$db->statement('create table types (id integer primary key,category_id integer,level_id integer,deleted_at text)');$db->statement("insert into types values (1,1,1,null),(2,2,1,null),(3,2,2,'2001-01-01'),(4,2,3,null)");$db->statement('create table levels (id integer primary key,active integer)');$db->statement('insert into levels values (1,1),(2,0),(3,1)');$cases=[];
foreach(['raw','model'] as $kind)foreach(['inner','left'] as $joinKind)foreach([false,true] as $not)foreach([false,true] as $or)foreach(['raw','callback','model-scoped','model-unscoped','nested'] as $sourceKind){
    $query=$kind==='raw'?$db->table('users'):ExistenceUser::query();
    $configure=fn($q)=>$q->from('types')->selectRaw('1')->whereRaw('types.id = profiles.type_id')->where('category_id',2)->whereNull('types.deleted_at');
    $raw=$db->query();$configure($raw);if($sourceKind==='nested')$raw->whereIn('level_id',$db->table('levels')->select('id')->where('active',true));
    $model=ExistenceType::query()->selectRaw('1')->whereRaw('types.id = profiles.type_id')->where('category_id',2);if($sourceKind==='model-unscoped')$model->withTrashed();
    $source=match($sourceKind){'raw','nested'=>$raw,'callback'=>$configure,'model-scoped','model-unscoped'=>$model};
    $query->join('profiles',function($join)use($source,$not,$or){$join->on('users.id','=','profiles.user_id');$method=($or?'orWhere':'where').($not?'NotExists':'Exists');$join->$method($source);},type:$joinKind)->where('users.id','>',0)->select('users.id as user_id','profiles.id as profile_id');
    $cases[]=['kind'=>$kind,'join'=>$joinKind,'not'=>$not,'or'=>$or,'source'=>$sourceKind,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'rows'=>$query->orderBy('user_id')->orderBy('profile_id')->get()->map(fn($r)=>$r instanceof Illuminate\Database\Eloquent\Model?$r->getAttributes():(array)$r)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
