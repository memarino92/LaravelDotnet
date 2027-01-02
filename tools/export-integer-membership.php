<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR)['fixtures']['integer-membership'];
foreach($spec['files'] as $path=>$hash) if(hash_file('sha256',$argv[1].'/'.basename($path))!==$hash) throw new RuntimeException('Original integer membership tests changed.');
foreach($spec['runtimeFiles'] as $path=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$path)!==$hash) throw new RuntimeException('Pinned integer membership runtime changed: '.$path);
// DatabaseQueryBuilderTest::testWhereIntegerInRaw/OrWhereIntegerInRaw/WhereIntegerNotInRaw/
// OrWhereIntegerNotInRaw/EmptyWhereIntegerInRaw/EmptyWhereIntegerNotInRaw.
enum IntegerMembershipStatus:int {case FOO=5;}
class IntegerMembershipUser extends Illuminate\Database\Eloquent\Model {protected $table='users';public $timestamps=false;}
$capsule=new Illuminate\Database\Capsule\Manager();$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:']);$capsule->setAsGlobal();$capsule->bootEloquent();$db=$capsule->getConnection();
$db->statement('create table users (id integer primary key)');$db->statement('insert into users values (-9223372036854775808),(-2),(0),(1),(2),(3),(5),(10),(9223372036854775807)');
$value=static fn($v)=>['kind'=>'value','value'=>$v];$enum=['kind'=>'enum'];$float=static fn($v)=>['kind'=>'float','value'=>$v];
$samples=[
    'empty'=>[],
    'basic'=>[$value('1a'),$value(2),$enum],
    'nested'=>[['id'=>$value('1a')],['id'=>$value(2)],['any'=>[$value('3'),$enum]]],
    'coercions'=>[$value(null),$value(false),$value(true),$float('2.9'),$float('-2.9'),$value(' 5.8x'),$value('junk'),$value('-2suffix'),$float('-0.0')],
    'unsafe'=>[$value('1); drop table users; --'),$value('+2foo'),$value('0x10'),$value('1e1suffix')],
    'bounds'=>[$value('9223372036854775808'),$value('-9223372036854775809'),$value('9223372036854775807'),$value('-9223372036854775808')],
    'floats'=>[$float('1e19'),$float('-1e19'),$float('INF'),$float('-INF'),$float('NAN')],
    'empty-nested'=>[[],['empty'=>[]],['nested'=>[$enum,$value('2')]]]
];
$convert=static function($descriptor) use(&$convert){if(isset($descriptor['kind']))return match($descriptor['kind']){'enum'=>IntegerMembershipStatus::FOO,'float'=>match($descriptor['value']){'INF'=>INF,'-INF'=>-INF,'NAN'=>NAN,default=>(float)$descriptor['value']},default=>$descriptor['value']};return array_map($convert,$descriptor);};
$cases=[];
foreach($samples as $name=>$descriptors)foreach(['raw','model'] as $kind)foreach(['array','collection'] as $container)foreach(['whereIntegerInRaw','orWhereIntegerInRaw','whereIntegerNotInRaw','orWhereIntegerNotInRaw'] as $method)foreach([-2,2] as $minimum){
    $query=$kind==='raw'?$db->table('users'):IntegerMembershipUser::query();$query->where('id','>=',$minimum);$values=$convert($descriptors);if($container==='collection')$values=collect($values);$query->$method('id',$values);
    $cases[]=['sample'=>$name,'values'=>$descriptors,'kind'=>$kind,'container'=>$container,'method'=>$method,'minimum'=>$minimum,'sql'=>$query->toSql(),'bindings'=>$query->getBindings(),'ids'=>$query->orderBy('id')->pluck('id')->all()];
}
file_put_contents($argv[2],json_encode(['cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
