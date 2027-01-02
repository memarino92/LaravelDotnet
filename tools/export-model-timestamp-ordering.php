<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['model-timestamp-ordering'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original timestamp ordering tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned timestamp runtime changed: '.$path);
class FixtureTimestampPost extends Illuminate\Database\Eloquent\Model {
    protected $table='test_posts';
    protected $casts=['created_at'=>'datetime','published_at'=>'datetime'];
}
class FixtureTimestampCustom extends FixtureTimestampPost {const CREATED_AT='published_at';}
class FixtureTimestampDisabled extends FixtureTimestampPost {const CREATED_AT=null;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();
$db=$capsule->getConnection();
$db->statement('create table test_posts (id integer primary key, user_id integer, title text, created_at text, published_at text)');
$db->statement('create table test_users (id integer primary key, created_at text)');
$db->table('test_users')->insert(['id'=>1,'created_at'=>'2000-01-01 00:00:00']);
for($id=1;$id<=6;$id++)$db->table('test_posts')->insert(['id'=>$id,'user_id'=>1,'title'=>'Title '.$id,'created_at'=>sprintf('2000-01-01 00:%02d:00',$id),'published_at'=>sprintf('2000-01-01 00:%02d:00',7-$id)]);
$cases=[];$db->enableQueryLog();
foreach(['standard','custom','disabled'] as $kind) foreach([false,true] as $joined) foreach([null,'test_posts.id','test_posts.published_at'] as $column) foreach(['latest','oldest'] as $direction) foreach([1,2,4] as $size){
    $build=static function()use($kind,$joined,$column,$direction){
        $query=match($kind){'custom'=>FixtureTimestampCustom::query(),'disabled'=>FixtureTimestampDisabled::query(),default=>FixtureTimestampPost::query()};
        if($joined)$query->join('test_users','test_users.id','=','test_posts.user_id');
        return $query->select('test_posts.*')->$direction($column);
    };
    $capture=static function($page,$cursor)use($db){$array=$page->toArray();$array['data']=$page->pluck('id')->all();return ['cursor'=>$cursor?->toArray(),'array'=>$array,'queries'=>count($db->getQueryLog())];};
    $frames=[];$cursor=null;
    for($step=0;$step<7;$step++){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);$cursor=$page->nextCursor();if($cursor===null)break;}
    if(($cursor=$page->previousCursor())!==null){$db->flushQueryLog();$page=$build()->cursorPaginate($size,['*'],'after',$cursor);$frames[]=$capture($page,$cursor);}
    $cases[]=['kind'=>$kind,'joined'=>$joined,'column'=>$column,'direction'=>$direction,'perPage'=>$size,'frames'=>$frames];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
