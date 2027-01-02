<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['join-subquery-membership'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);



// DatabaseQueryBuilderTest::testJoinWhereInSubquery, testJoinWhereIn, testJoinWhereNotIn.
class JoinMembershipUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
class JoinMembershipProfile extends Illuminate\Database\Eloquent\Model {use Illuminate\Database\Eloquent\SoftDeletes;protected $table='profiles';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('insert into users values (1),(2),(3),(4)');$db->statement('create table profiles (id integer primary key,user_id integer,score integer,deleted_at text)');$db->statement("insert into profiles values (1,1,10,null),(2,2,20,null),(3,3,30,'2001-01-01'),(4,null,40,null),(5,4,50,null)");$cases=[];
foreach(['raw','model'] as $kind)foreach(['inner','left'] as $joinKind)foreach([false,true] as $not)foreach([false,true] as $or)foreach(['string','expression'] as $columnKind)foreach(['raw','callback','model-scoped','model-unscoped','derived'] as $sourceKind){
    $query=$kind==='raw'?$db->table('users'):JoinMembershipUser::query();
    $configure=fn($q)=>$q->from('profiles')->select('profiles.user_id')->where('profiles.score','>=',20)->whereNull('profiles.deleted_at');
    $raw=$db->query();$configure($raw);$model=JoinMembershipProfile::query()->select('profiles.user_id')->where('profiles.score','>=',20);if($sourceKind==='model-unscoped')$model->withTrashed();
    $derived=$db->query()->fromSub($db->table('profiles')->where('score','>=',20),'eligible')->select('eligible.user_id')->where('eligible.score','<',50);
    $source=match($sourceKind){'raw'=>$raw,'callback'=>$configure,'model-scoped','model-unscoped'=>$model,'derived'=>$derived};
    $column=$columnKind==='string'?'users.id':$db->raw('coalesce(users.id, 0)');
    $query->join('profiles',function($join)use($column,$source,$not,$or){$join->on('users.id','=','profiles.user_id');$method=($or?'orWhere':'where').($not?'NotIn':'In');$join->$method($column,$source);},type:$joinKind)->where('users.id','>',0)->select('users.id as user_id','profiles.id as profile_id');
    $cases[]=['kind'=>$kind,'join'=>$joinKind,'not'=>$not,'or'=>$or,'column'=>$columnKind,'source'=>$sourceKind,'sql'=>$query->toRawSql(),'bindings'=>$query->getBindings(),'rows'=>$query->orderBy('user_id')->orderBy('profile_id')->get()->map(fn($r)=>$r instanceof Illuminate\Database\Eloquent\Model?$r->getAttributes():(array)$r)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
