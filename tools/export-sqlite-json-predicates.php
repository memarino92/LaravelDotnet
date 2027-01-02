<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['sqlite-json-predicates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original SQLite JSON tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned JSON runtime changed: '.$path);
// testWhereJsonContainsSqlite, DoesntContainSqlite, ContainsKeySqlite, DoesntContainKeySqlite and LengthSqlite.
class FixtureJsonUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();$db->statement('create table users (id integer primary key, options text)');
$values=[['langs'=>['en','fr'],'nested'=>['value'=>1],'maybe'=>null,'matrix'=>[['en','de'],['fr']],'a.b'=>['en'],"O'Reilly"=>['en'],'язык'=>['ru'],'@p0'=>'literal'],['langs'=>['fr'],'nested'=>['value'=>false],'matrix'=>[],'a.b'=>null],['langs'=>[],'nested'=>['value'=>'en'],'flag'=>true],['en',1,true,false,null,''],null,null,'en',[],new stdClass(),1,true,false];
$documents=[];foreach($values as $index=>$value){$json=$index===4?null:json_encode($value,JSON_UNESCAPED_UNICODE|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR);$documents[]=$json;$db->table('users')->insert(['id'=>$index+1,'options'=>$json]);}
$paths=['options','users.options->langs','options->nested->value','options->matrix[0][1]',"options->O'Reilly",'options->язык','options->a.b','options->@p0'];$cases=[];$db->enableQueryLog();
$emit=static function($kind,$method,$column,$value,$expression,$comparison,$baseline)use($db,&$cases){
    $query=$kind==='raw'?$db->table('users'):FixtureJsonUser::query();if($baseline)$query->where('id',0);$input=$expression?new Illuminate\Database\Query\Expression($value):$value;$db->flushQueryLog();
    if(str_contains($method,'Length'))$same=$query->$method($column,$comparison,$input)===$query;
    elseif(str_contains($method,'Key'))$same=$query->$method($column)===$query;
    else $same=$query->$method($column,$input)===$query;
    $query->select('id')->orderBy('id');$base=$kind==='raw'?$query:$query->getQuery();$sql=$base->toSql();$bindings=$base->getBindings();$before=count($db->getQueryLog());$ids=$query->get()->pluck('id')->all();
    $cases[]=['kind'=>$kind,'method'=>$method,'column'=>$column,'value'=>$value,'expression'=>$expression,'comparison'=>$comparison,'baseline'=>$baseline,'expected'=>['same'=>$same,'sql'=>$sql,'bindings'=>$bindings,'before'=>$before,'ids'=>$ids,'queries'=>count($db->getQueryLog())]];
};
foreach(['raw','model'] as $kind)foreach($paths as $column)foreach([false,true] as $baseline){
    foreach(['WhereJsonContains','OrWhereJsonContains','WhereJsonDoesntContain','OrWhereJsonDoesntContain'] as $method){foreach(['en',1,true,false,null,'1'] as $value)$emit($kind,$method,$column,$value,false,null,$baseline);$emit($kind,$method,$column,"'en'",true,null,$baseline);}
    foreach(['WhereJsonContainsKey','OrWhereJsonContainsKey','WhereJsonDoesntContainKey','OrWhereJsonDoesntContainKey'] as $method)$emit($kind,$method,$column,null,false,null,$baseline);
    foreach(['WhereJsonLength','OrWhereJsonLength'] as $method)foreach(['=','>'] as $comparison){foreach([0,1,2,'2tail',1.9,null,[2,99]] as $value){if($value===null&&$comparison!== '=')continue;$emit($kind,$method,$column,$value,false,$comparison,$baseline);}$emit($kind,$method,$column,'0',true,$comparison,$baseline);}
}
$selectors=[];foreach(['options->langs[0]','options->nested->value','options->maybe','options->missing',"options->O'Reilly",'options->язык','options->a.b','options->@p0'] as $column){
    $query=$db->table('users')->select('id',$column.' as selected')->orderBy('id');$selectors[]=['column'=>$column,'sql'=>$query->toSql(),'items'=>$query->get()->map(static fn($row)=>(array)$row)->all(),'nullIds'=>$db->table('users')->whereNull($column)->orderBy('id')->pluck('id')->all(),'valueIds'=>$db->table('users')->where($column,'en')->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['documents'=>$documents,'cases'=>$cases,'selectors'=>$selectors],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
