<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['chunked-query-reads'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original chunk tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned batching runtime changed: '.$path);
// Translates testChunkWithLastChunkComplete/Partial, testChunkCanBeStoppedByReturningFalse,
// and testChunkWithCountZero, then exercises their bounds with model/derived APIs.
class FixtureBatchRecord extends Illuminate\Database\Eloquent\Model {protected $table='records';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table records (id integer primary key, name text)');for($id=1;$id<=5;$id++)$db->table('records')->insert(['id'=>$id,'name'=>'record'.$id]);
$db->enableQueryLog();$cases=[];
foreach(['raw','model'] as $kind) foreach(['chunk','each','map','lazy'] as $mode) foreach($mode==='lazy'?[1,2]:[0,2] as $size) foreach([0,4,5] as $maximum) foreach([0,1] as $offset) foreach([null,0,3] as $limit) foreach($mode==='map'?[0]:[0,1] as $stop){
    $query=$kind==='model'?FixtureBatchRecord::query():$db->table('records')->orderBy('id');$query->where('id','<=',$maximum)->offset($offset);if($limit!==null)$query->limit($limit);
    $seen=[];$db->flushQueryLog();
    if($mode==='chunk')$value=$query->chunk($size,static function($rows,$page)use(&$seen,$stop){$seen[]=['page'=>$page,'ids'=>$rows->pluck('id')->all()];return $stop===0||$page<$stop;});
    elseif($mode==='each')$value=$query->each(static function($item,$key)use(&$seen,$stop){$seen[]=['id'=>$item->id,'key'=>$key];return $stop===0||count($seen)<$stop;},$size);
    elseif($mode==='map')$value=$query->chunkMap(static fn($item)=>$item->id*10,$size)->all();
    else{$stream=$query->lazy($size);$value=($stop===0?$stream:$stream->take($stop))->pluck('id')->values()->all();}
    $base=$kind==='model'?$query->getQuery():$query;
    $cases[]=['kind'=>$kind,'mode'=>$mode,'size'=>$size,'maximum'=>$maximum,'offset'=>$offset,'limit'=>$limit,'stop'=>$stop,'expected'=>['seen'=>$seen,'value'=>$value,'queries'=>count($db->getQueryLog()),'limit'=>$base->getLimit(),'offset'=>$base->getOffset()]];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
