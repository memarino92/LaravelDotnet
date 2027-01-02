<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['query-callback-composition'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original query callback tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned query callback runtime changed: '.$path);
// testTapCallback, testPipeCallback and the When/Unless callback/default/return cases.
class FixtureCallbackUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key, email text)');$db->table('users')->insert([['id'=>1,'email'=>'foo'],['id'=>2,'email'=>'bar']]);$db->enableQueryLog();
$fresh=static fn($kind)=>$kind==='raw'?$db->table('users'):FixtureCallbackUser::query();
$describe=static function($result,$query,$error)use($db){
    $builder=$result instanceof Illuminate\Database\Query\Builder||$result instanceof Illuminate\Database\Eloquent\Builder;
    $value=$builder?$result->get()->pluck('id')->all():($result instanceof Illuminate\Support\Collection?$result->toArray():$result);
    $original=$query->get()->pluck('id')->all();return ['same'=>$result===$query,'type'=>$error!==null?'error':($builder?'query':'value'),'value'=>$value,'original'=>$original];
};
$cases=[];
foreach(['raw','model'] as $kind)foreach(['tap','pipe'] as $method)foreach(['null','void','number','false','zero','empty','array','query','replacement','rows','throw'] as $mode){
    $query=$fresh($kind)->where('email','foo');$db->flushQueryLog();$result=null;$error=null;
    $callback=static function($target)use($mode,$fresh,$kind){return match($mode){'number'=>5,'false'=>false,'zero'=>0,'empty'=>'','array'=>[],'query'=>$target->where('id',1),'replacement'=>$fresh($kind)->where('id',2),'rows'=>$target->get(),'throw'=>throw new RuntimeException('callback'),default=>null};};
    if($mode==='void')$callback=static function($target):void{};
    try{$result=$query->$method($callback);}catch(RuntimeException $exception){$error=$exception->getMessage();}
    $before=count($db->getQueryLog());$expected=$describe($result,$query,$error);$expected['before']=$before;$expected['queries']=count($db->getQueryLog());$expected['seen']=[];$expected['error']=$error;
    $cases[]=['kind'=>$kind,'method'=>$method,'mode'=>$mode,'expected'=>$expected];
}
foreach(['raw','model'] as $kind)foreach(['when','unless'] as $method)foreach([null,false,0,'0','',[],[1],'yes'] as $condition)foreach([false,true] as $otherwise)foreach([false,true] as $deferred)foreach(['null','query','number','replacement'] as $mode){
    $query=$fresh($kind);$db->flushQueryLog();$seen=[];
    $callback=static function($target,$resolved,$branch)use(&$seen,$mode,$fresh,$kind){$seen[]=['branch'=>$branch,'condition'=>$resolved];$target->where('id',$branch==='callback'?1:2);return match($mode){'query'=>$target,'number'=>5,'replacement'=>$fresh($kind)->where('id',2),default=>null};};
    $input=$deferred?static fn($target)=>$condition:$condition;
    $result=$query->$method($input,static fn($target,$resolved)=>$callback($target,$resolved,'callback'),$otherwise?static fn($target,$resolved)=>$callback($target,$resolved,'default'):null);
    $before=count($db->getQueryLog());$expected=$describe($result,$query,null);$expected['before']=$before;$expected['queries']=count($db->getQueryLog());$expected['seen']=$seen;$expected['error']=null;
    $cases[]=['kind'=>$kind,'method'=>$method,'mode'=>$mode,'condition'=>$condition,'otherwise'=>$otherwise,'deferred'=>$deferred,'expected'=>$expected];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
