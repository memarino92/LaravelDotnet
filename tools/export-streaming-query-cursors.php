<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['streaming-query-cursors'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original streaming retrieval tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned streaming runtime changed: '.$path);
// Extends testBasicModelRetrieval's model/raw cursor assertions with bounds and query composition.
class FixtureStreamRecord extends Illuminate\Database\Eloquent\Model {
    use Illuminate\Database\Eloquent\SoftDeletes;
    protected $table='records';public $timestamps=false;protected $casts=['created_at'=>'datetime'];
    public function notes(){return $this->hasMany(FixtureStreamNote::class,'record_id');}
}
class FixtureStreamNote extends Illuminate\Database\Eloquent\Model {protected $table='notes';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table records (id integer primary key, team integer, name text, created_at text, deleted_at text)');$db->statement('create table notes (id integer primary key, record_id integer)');
for($id=1;$id<=5;$id++){$db->table('records')->insert(['id'=>$id,'team'=>$id%2,'name'=>$id===5?null:'record'.$id,'created_at'=>'2000-01-01 00:00:00','deleted_at'=>$id===3?'2000-01-01 00:00:00':null]);$db->table('notes')->insert(['id'=>$id,'record_id'=>$id]);}
$db->enableQueryLog();$cases=[];
foreach(['raw','model','eager','all'] as $kind)foreach(['basic','union','subquery','group'] as $shape)foreach([0,2,5] as $maximum)foreach([0,1] as $offset)foreach([null,0,2] as $limit)foreach([0,1] as $take){
    // SQLite requires LIMIT with a normal OFFSET; group-limit offsets are compiled into row bounds.
    if($offset!==0&&$limit===null&&$shape!=='group')continue;
    $query=$kind==='raw'?$db->table('records'):FixtureStreamRecord::query();if($kind==='all')$query->withTrashed();if($kind==='eager')$query->with('notes');
    if($shape==='union'){$query->where('id','<=',2);$arm=$kind==='raw'?$db->table('records'):FixtureStreamRecord::query();if($kind==='all')$arm->withTrashed();$query->unionAll($arm->where('id','>',2)->where('id','<=',$maximum)->select('id','team','name','created_at'));}
    elseif($shape==='subquery')$query->fromSub($db->table('records')->where('id','>',1),'records');
    $query->where('id','<=',$maximum)->select('id','team','name','created_at')->orderBy('id');if($offset!==0||$limit!==null)$query->offset($offset);if($limit!==null)$query->limit($limit);if($shape==='group')$query->groupLimit(1,'team');
    $db->flushQueryLog();$stream=$query->cursor();$before=count($db->getQueryLog());if($take!==0)$stream=$stream->take($take);
    $loaded=[];$items=$stream->map(static function($item)use($kind,&$loaded){if($kind!=='raw')$loaded[]=$item->relationLoaded('notes');return $kind==='raw'?(array)$item:$item->toArray();})->values()->all();
    $cases[]=['kind'=>$kind,'shape'=>$shape,'maximum'=>$maximum,'offset'=>$offset,'limit'=>$limit,'take'=>$take,'expected'=>['items'=>$items,'before'=>$before,'queries'=>count($db->getQueryLog()),'loaded'=>$loaded]];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
