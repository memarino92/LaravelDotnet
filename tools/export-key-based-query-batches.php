<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['key-based-query-batches'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original key chunk tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned key batching runtime changed: '.$path);
// Original cases: testChunkByIdOnArrays, testChunkPaginatesUsingIdWithLastChunkComplete/Partial,
// testChunkPaginatesUsingIdWithCountZero, testChunkPaginatesUsingIdWithAlias and testChunkPaginatesUsingIdDesc.
class FixtureKeyRecord extends Illuminate\Database\Eloquent\Model {protected $table='records';public $timestamps=false;}
class FixtureKeyText extends FixtureKeyRecord {protected $table='tokens';protected $casts=['id'=>'integer'];}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table records (id integer primary key, name text)');$db->statement('create table tokens (id text primary key, name text)');
for($id=1;$id<=5;$id++)$db->table('records')->insert(['id'=>$id,'name'=>'record'.$id]);foreach(['01','02','10','20','30'] as $id)$db->table('tokens')->insert(['id'=>$id,'name'=>'token'.$id]);
$db->enableQueryLog();$cases=[];
$emit=static function(string $kind,string $shape,string $mode,int $size,int $maximum,int $offset,?int $limit,int $stop)use($db,&$cases):void{
    $text=in_array($shape,['text','mutate'],true);$table=$text?'tokens':'records';$query=$kind==='raw'?$db->table($table):($text?FixtureKeyText::query():FixtureKeyRecord::query());
    $column=$shape==='alias'?'records.id':null;$alias=$shape==='alias'?'rid':null;$key=$alias??'id';
    $query->where('id','<=',$text?'30':$maximum)->offset($offset);if($limit!==null)$query->limit($limit);
    if($shape==='alias')$query->select('id as rid','name');elseif($shape==='missing')$query->select('name');
    $clones=0;if($kind==='model')$query->onClone(static function()use(&$clones){$clones++;});
    $seen=[];$value=null;$error=null;$db->flushQueryLog();
    $batch=static function($items,$page)use(&$seen,$stop,$shape,$key){$seen[]=['page'=>$page,'ids'=>$items->pluck($key)->all()];if($shape==='mutate')foreach($items as $item)$item->id=999;return $stop===0||$page<$stop;};
    try{
        if($mode==='each')$value=$query->eachById(static function($item,$index)use(&$seen,$stop,$key,$shape){$seen[]=['id'=>$item->$key,'key'=>$index];if($shape==='mutate')$item->id=999;return $stop===0||count($seen)<$stop;},$size,$column,$alias);
        elseif(str_starts_with($mode,'lazy')){$stream=$mode==='lazy-desc'?$query->lazyByIdDesc($size,$column,$alias):$query->lazyById($size,$column,$alias);if($stop!==0)$stream=$stream->take($stop);$value=$stream->map(static function($item)use($key,$shape){$value=$item->$key??null;if($shape==='mutate')$item->id=999;return $value;})->values()->all();}
        elseif($mode==='desc')$value=$query->chunkByIdDesc($size,$batch,$column,$alias);
        else $value=$query->chunkById($size,$batch,$column,$alias);
    }catch(RuntimeException $exception){$error=$exception->getMessage();}
    $base=$kind==='model'?$query->getQuery():$query;
    $cases[]=['kind'=>$kind,'shape'=>$shape,'mode'=>$mode,'size'=>$size,'maximum'=>$maximum,'offset'=>$offset,'limit'=>$limit,'stop'=>$stop,'expected'=>['seen'=>$seen,'value'=>$value,'error'=>$error,'queries'=>count($db->getQueryLog()),'clones'=>$clones,'limit'=>$base->getLimit(),'offset'=>$base->getOffset()]];
};
foreach(['raw','model'] as $kind)foreach(['standard','alias'] as $shape)foreach(['asc','desc','each','lazy-asc','lazy-desc'] as $mode)foreach([0,4,5] as $maximum)foreach([0,1] as $offset)foreach([null,0,3] as $limit)foreach([0,1] as $stop)$emit($kind,$shape,$mode,2,$maximum,$offset,$limit,$stop);
foreach(['raw','model'] as $kind){foreach(['asc','desc','each'] as $mode)$emit($kind,'standard',$mode,0,5,1,3,0);foreach(['asc','desc','each','lazy-asc','lazy-desc'] as $mode)$emit($kind,'text',$mode,2,5,1,3,0);foreach(['asc','lazy-asc'] as $mode)foreach([1,2] as $maximum)foreach([0,1] as $stop)$emit($kind,'missing',$mode,2,$maximum,0,null,$stop);}
foreach(['asc','desc','each','lazy-asc','lazy-desc'] as $mode)$emit('model','mutate',$mode,2,5,0,null,0);
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
