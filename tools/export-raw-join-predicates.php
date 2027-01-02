<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['raw-join-predicates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);



// DatabaseQueryBuilderTest::testJoinsWithAdvancedConditions, using SQLite strftime for year extraction.
class RawPredicateUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('insert into users values (1),(2),(3),(4)');$db->statement('create table contacts (id integer primary key,user_id integer,role text,disabled integer,created_at text,score integer,note text)');$db->statement("insert into contacts values (1,1,'admin',0,'2016-01-01',10,'@p0'),(2,2,'user',null,'2015-01-01',20,'?'),(3,3,'user',1,'2016-02-01',null,'z'),(4,4,'admin',1,null,30,'alpha')");$cases=[];
foreach(['raw','model'] as $kind)foreach(['join','where'] as $location)foreach(['inner','left'] as $joinKind)foreach([false,true] as $or)foreach([false,true] as $nested)foreach(['string','expression'] as $contract)foreach(['score','role','null','quoted','comment','calendar'] as $shape){
    [$sql,$bindings]=match($shape){'score'=>['contacts.score >= ?',[20]],'role'=>['contacts.role = ?',['admin']],'null'=>['contacts.disabled is ?',[null]],'quoted'=>["(contacts.note = ? or '? @p0' = '? @p0')",['?']],'comment'=>['contacts.score >= ? /* ? @p0 */ and contacts.role != ?',[10,'blocked']],'calendar'=>["strftime('%Y', contacts.created_at) = ?",['2016']]};
    $query=$kind==='raw'?$db->table('users'):RawPredicateUser::query();$raw=$contract==='expression'?$db->raw($sql):$sql;$method=$or?'orWhereRaw':'whereRaw';
    $apply=function($target)use($raw,$bindings,$method,$or,$nested,$location){$group=function($q)use($raw,$bindings,$method,$or,$location){$q->where($location==='join'?'contacts.id':'users.id','>',$or?3:0);$q->$method($raw,$bindings);};if($nested)$target->where($group);else $group($target);};
    $query->join('contacts',function($join)use($apply,$location){$join->on('users.id','=','contacts.user_id');if($location==='join')$apply($join);},type:$joinKind);if($location==='where')$apply($query);
    $query->where('users.id','>',0)->select('users.id as user_id','contacts.id as contact_id');
    $cases[]=['kind'=>$kind,'location'=>$location,'join'=>$joinKind,'or'=>$or,'nested'=>$nested,'contract'=>$contract,'shape'=>$shape,'fragment'=>$sql,'values'=>$bindings,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'rows'=>$query->orderBy('user_id')->orderBy('contact_id')->get()->map(fn($r)=>$r instanceof Illuminate\Database\Eloquent\Model?$r->getAttributes():(array)$r)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
