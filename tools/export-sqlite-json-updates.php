<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['sqlite-json-updates'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original SQLite JSON update tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned JSON update runtime changed: '.$path);
// testSQLiteUpdateWrappingJsonArray, NestedJsonArray and JsonPathArrayIndex.
class FixtureJsonUpdateUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
date_default_timezone_set('UTC');$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key, name text, options text, meta text, group_id integer, created_at text)');$db->statement('create table memberships (user_id integer, active integer)');$db->table('memberships')->insert([['user_id'=>1,'active'=>1],['user_id'=>2,'active'=>0],['user_id'=>3,'active'=>1]]);
$data=static fn($value)=>['kind'=>'data','value'=>$value];$expression=static fn($value)=>['kind'=>'expression','value'=>$value];$date=['kind'=>'date','value'=>'2019-08-06 00:00:00'];
$sets=[
    'whole'=>['options'=>$data(['2fa'=>false,'presets'=>['laravel','vue']]),'group_id'=>$expression('45'),'created_at'=>$date],
    'nested'=>['options->name'=>$data('Taylor'),'group_id'=>$expression('45'),'options->security'=>$data(['2fa'=>false,'presets'=>['laravel','vue']]),'options->sharing->twitter'=>$data('username'),'created_at'=>$date],
    'remove'=>['options->remove'=>$data(null),'options->name'=>$data(null),'meta->flag'=>$data(false)],
    'arrays'=>['options->langs'=>$data(['en','fr']),'meta->tags'=>$data([1,true,null]),'name'=>$data('changed')],
    'qualified'=>['users.options->name'=>$data('日本 / Ω'),'users.meta->url'=>$data('https://example.com/a'),'users.name'=>$data('qualified')],
    'indexes'=>['options->[1]->enabled'=>$data(false),'meta->tags[0][2]'=>$data('large')],
    'numeric'=>['options->0'=>$data('zero'),'options->1'=>$data('one'),'meta->matrix->0->0'=>$data('en')],
    'conflict'=>['options'=>$data(['discard'=>true]),'options->name'=>$data('kept')],
    'overlap'=>['options->profile->value'=>$data(42),'options->profile'=>$data(['final'=>true])],
    'numbers'=>['options->values'=>$data([1.0,-0.0,1.0e-5,1.0e20,1.23456789])]
];
$seed=[['id'=>1,'name'=>'one','options'=>json_encode(['name'=>'old','remove'=>'gone','profile'=>['existing'=>true],'security'=>['2fa'=>true,'presets'=>['old']]],JSON_THROW_ON_ERROR),'meta'=>'{"tags":["small"],"keep":true}','group_id'=>1,'created_at'=>null],['id'=>2,'name'=>'two','options'=>null,'meta'=>null,'group_id'=>2,'created_at'=>null],['id'=>3,'name'=>'three','options'=>'[null,{"enabled":true}]','meta'=>'{}','group_id'=>3,'created_at'=>null]];
$db->enableQueryLog();$cases=[];
foreach($sets as $name=>$descriptors)foreach(['raw','model'] as $kind)foreach(['basic','limit','join','json-filter'] as $shape)foreach([0,1,3] as $target){
    $db->table('users')->delete();$db->table('users')->insert($seed);$query=$kind==='raw'?$db->table('users'):FixtureJsonUpdateUser::query();$query->where('id','<=',$target);
    if($shape==='limit')$query->orderBy('id','desc')->limit(1);elseif($shape==='join')$query->join('memberships','users.id','=','memberships.user_id')->where('memberships.active',1);elseif($shape==='json-filter')$query->where('options->[1]->enabled',true);
    $values=[];foreach($descriptors as $column=>$descriptor)$values[$column]=match($descriptor['kind']){'expression'=>new Illuminate\Database\Query\Expression($descriptor['value']),'date'=>new DateTimeImmutable($descriptor['value']),default=>$descriptor['value']};
    $db->flushQueryLog();$affected=$query->update($values);$log=$db->getQueryLog()[0];$rows=$db->table('users')->orderBy('id')->get()->map(static fn($row)=>(array)$row)->all();
    $cases[]=['set'=>$name,'kind'=>$kind,'shape'=>$shape,'target'=>$target,'values'=>$descriptors,'expected'=>['affected'=>$affected,'sql'=>$log['query'],'bindings'=>$db->prepareBindings($log['bindings']),'rows'=>$rows,'queries'=>count($db->getQueryLog())]];
}
file_put_contents($argv[2],json_encode(['seed'=>$seed,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
