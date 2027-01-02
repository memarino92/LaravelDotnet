<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['sqlite-truncate'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);


// DatabaseQueryBuilderTest::testTruncateMethod*, testPreservedAreAppliedByTruncate.
class TruncateUser extends Illuminate\Database\Eloquent\Model {public $timestamps=false;protected $table='users';protected $guarded=[];}
$cases=[];
foreach(['raw','model'] as $kind)foreach(['users','prefix_users','main.users','archive.users','archive.prefix_users','odd"users'] as $table)foreach([false,true] as $callback)foreach([false,true] as $rollback){
    $capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();$db->statement("attach database ':memory:' as archive");
    $wrapped=$db->getQueryGrammar()->wrapTable($table);
    $db->statement("create table $wrapped (id integer primary key autoincrement,name text)");$db->table($table)->insert([['id'=>10,'name'=>'one'],['id'=>20,'name'=>'two']]);
    $model=new TruncateUser();$model->setTable($callback?'unused':$table);$query=$kind==='raw'?($callback?$db->query():$db->table($table)):$model->newQuery();$calls=0;
    if($callback)$query->beforeQuery(function($q)use($table,&$calls){$calls++;$q->from($table);});
    $query->where('id',999)->orderBy('id')->limit(1);
    $db->enableQueryLog();$db->flushQueryLog();if($rollback)$db->beginTransaction();$query->truncate();$log=$db->getQueryLog();$empty=$db->table($table)->count();$next=$db->table($table)->insertGetId(['name'=>'after']);
    if($rollback)$db->rollBack();
    $rows=$db->table($table)->orderBy('id')->get()->map(fn($r)=>(array)$r)->all();
    $cases[]=['kind'=>$kind,'table'=>$table,'callback'=>$callback,'rollback'=>$rollback,'calls'=>$calls,'sql'=>array_column($log,'query'),'bindings'=>array_column($log,'bindings'),'empty'=>$empty,'next'=>$next,'rows'=>$rows];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
