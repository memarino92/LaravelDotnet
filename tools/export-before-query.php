<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['before-query'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original before-query tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned before-query runtime changed: '.$path);

// DatabaseQueryBuilderTest::testPreserveAddsClosureToArray and testPreservedAreAppliedBy*.
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$db=$capsule->getConnection();
$cases=[];
foreach(['sql','get','first','exists','count','pagination-count','cursor','clone','apply','insert','ignore','id','using','upsert','update','delete','empty-insert'] as $operation)foreach([1,2,3] as $threshold){
    $db->statement('drop table if exists users');$db->statement('create table users (id integer primary key, name text)');$db->statement("insert into users values (1,'one'),(2,'two'),(3,'three')");
    $query=$db->query();$calls=[];
    $query->beforeQuery(function($q)use(&$calls){$calls[]='from';$q->from('users');});
    if(!in_array($operation,['insert','ignore','id','using','upsert','empty-insert']))$query->beforeQuery(function($q)use(&$calls,$threshold){$calls[]='where';$q->where('id','>=',$threshold);});
    $deferred=null;$result=null;
    switch($operation){
        case 'sql':$result=$query->toSql();break;
        case 'get':$result=$query->get()->pluck('id')->all();break;
        case 'first':$result=$query->first()->id;break;
        case 'exists':$result=$query->exists();break;
        case 'count':$result=$query->count();break;
        case 'pagination-count':$result=$query->getCountForPagination();break;
        case 'cursor':$cursor=$query->cursor();$deferred=count($calls);$result=$cursor->pluck('id')->all();break;
        case 'clone':$copy=clone $query;$result=$copy->get()->pluck('id')->all();break;
        case 'apply':$query->applyBeforeQueryCallbacks();$query->applyBeforeQueryCallbacks();$result=$query->get()->pluck('id')->all();break;
        case 'insert':$result=$query->insert(['id'=>4,'name'=>'four']);break;
        case 'ignore':$result=$query->insertOrIgnore(['id'=>4,'name'=>'four']);break;
        case 'id':$result=$query->insertGetId(['name'=>'four']);break;
        case 'using':$result=$query->insertUsing(['id','name'],$db->query()->selectRaw("4, 'four'"));break;
        case 'upsert':$result=$query->upsert([['id'=>4,'name'=>'four']],['id'],['name']);break;
        case 'update':$result=$query->update(['name'=>'changed']);break;
        case 'delete':$result=$query->delete();break;
        case 'empty-insert':$result=$query->insert([]);break;
    }
    $cases[]=['operation'=>$operation,'threshold'=>$threshold,'result'=>$result,'calls'=>$calls,'pending'=>count($query->beforeQueryCallbacks),'deferred'=>$deferred,'rows'=>$db->table('users')->orderBy('id')->get()->map(fn($r)=>(array)$r)->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
