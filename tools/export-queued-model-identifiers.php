<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['queued-model-identifiers']['installedFiles']as$file=>$hash)if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
class Record extends \Illuminate\Database\Eloquent\Model { public function Child(){} public function Parent(){} }
class OtherRecord extends Record {}
class CustomModels extends \Illuminate\Database\Eloquent\Collection {}
class Serializer {use \Illuminate\Queue\SerializesAndRestoresModelIdentifiers; public function capture($value,$relations){return $this->getSerializedPropertyValue($value,$relations);} public function restore($value){return $this->getRestoredPropertyValue($value);} }
function shape($value){if($value instanceof \Illuminate\Contracts\Database\ModelIdentifier)return['class'=>$value->class?(str_contains($value->class,'\\')?substr($value->class,strrpos($value->class,'\\')+1):$value->class):null,'id'=>$value->id,'relations'=>array_values($value->relations),'connection'=>$value->connection,'collectionClass'=>$value->collectionClass?substr($value->collectionClass,strrpos($value->collectionClass,'\\')+1):null];return$value;}
$first=(new Record)->setRawAttributes(['id'=>2])->setConnection('jobs');$second=(new Record)->setRawAttributes(['id'=>1])->setConnection('jobs');
$first->setRelation('Child',null)->setRelation('Parent',null)->setRelation('synthetic',null);$second->setRelation('Parent',null);
$serializer=new Serializer;$cases=[];
foreach(['model'=>$first,'collection'=>new \Illuminate\Database\Eloquent\Collection([$first,$second,$first]),'custom'=>new CustomModels([$first]),'empty'=>new \Illuminate\Database\Eloquent\Collection]as$kind=>$value)foreach([true,false]as$relations)$cases[]=['kind'=>$kind,'withRelations'=>$relations,'output'=>shape($serializer->capture($value,$relations))];
foreach(['types','connections']as$kind){$other=$kind==='types'?new OtherRecord:(new Record)->setConnection('other');$collection=new \Illuminate\Database\Eloquent\Collection([$first,$other]);$error=null;try{$serializer->capture($collection,true);}catch(\LogicException$failure){$error=$failure->getMessage();}$cases[]=['kind'=>$kind,'error'=>$error];}

$capsule=new \Illuminate\Database\Capsule\Manager;$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:'],'write');$capsule->setAsGlobal();$capsule->bootEloquent();
$db=$capsule->getConnection('write');$db->statement('CREATE TABLE restored_records (id INTEGER PRIMARY KEY, name TEXT, deleted_at TEXT)');$db->statement("INSERT INTO restored_records VALUES (1,'first',NULL),(2,'deleted','2026-01-01')");
class RestoredRecord extends \Illuminate\Database\Eloquent\Model {use \Illuminate\Database\Eloquent\SoftDeletes;protected $table='restored_records';public $timestamps=false;}
foreach(['single','collection','missing']as$kind){
 $id=$kind==='collection'?[2,99,1,2]:($kind==='missing'?99:2);$identifier=new \Illuminate\Contracts\Database\ModelIdentifier(RestoredRecord::class,$id,[],'write');$output=null;$error=null;
 try{$restored=$serializer->restore($identifier);$output=$restored instanceof \Illuminate\Database\Eloquent\Collection?array_map(fn($model)=>['id'=>$model->getKey(),'name'=>$model->name,'connection'=>$model->getConnectionName()],$restored->all()):['id'=>$restored->getKey(),'name'=>$restored->name,'connection'=>$restored->getConnectionName()];}
 catch(\Illuminate\Database\Eloquent\ModelNotFoundException$failure){$error=['ids'=>$failure->getIds()];}
 $cases[]=['kind'=>'restore-'.$kind,'output'=>$output,'error'=>$error];
}

if(!is_dir($argv[1].'/Fixtures'))mkdir($argv[1].'/Fixtures');copy($argv[1].'/typed-properties.php',$argv[1].'/Fixtures/typed-properties.php');
eval('namespace Illuminate\\Tests\\Integration\\Queue;function config($key){if($key!=="database.default")throw new \\RuntimeException("Unexpected config key");return "write";}');
function relationShape($value){if($value instanceof \Illuminate\Database\Eloquent\Model)return$value->toArray();if($value instanceof \Illuminate\Support\Collection)return array_map(__NAMESPACE__.'\\relationShape',$value->all());if(is_array($value))return array_map(__NAMESPACE__.'\\relationShape',$value);return$value;}
class Assertions {
 public function assertFalse($actual){if($actual!==false)throw new \RuntimeException('Original assertFalse failed.');$GLOBALS['assertions'][]=['false',$actual];}

 public function expectExceptionObject($exception){$GLOBALS['expectedException']=$exception;}

 public function assertEquals($expected,$actual){if($expected!=$actual)throw new \RuntimeException('Original relation equality assertion failed.');$GLOBALS['assertions'][]=['equals',relationShape($actual)];}
 public function expectsDatabaseQueryCount($count){$GLOBALS['expectedQueries']=$count;$GLOBALS['db']->enableQueryLog();$GLOBALS['db']->flushQueryLog();}

 public function assertTrue($actual){if($actual!==true)throw new \RuntimeException('Original assertTrue failed.');$GLOBALS['assertions'][]=['true',$actual];}
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original assertSame failed.');if(is_string($actual)&&str_starts_with($actual,'O:')){$state=unserialize($actual)->__serialize();foreach($state as$key=>$value)$state[$key]=$value instanceof \Illuminate\Contracts\Database\ModelIdentifier?shape($value):(is_object($value)?get_object_vars($value):$value);$GLOBALS['assertions'][]=['serialized',$state];}else $GLOBALS['assertions'][]=['same',$actual];}
 public function assertCount($expected,$actual){if(count($actual)!==$expected)throw new \RuntimeException('Original assertCount failed.');$GLOBALS['assertions'][]=['count',count($actual)];}
 public function assertInstanceOf($expected,$actual){if(!$actual instanceof $expected)throw new \RuntimeException('Original assertInstanceOf failed.');$GLOBALS['assertions'][]=['instance',substr($expected,strrpos($expected,'\\')+1)];}
}
class_alias(Assertions::class,'Orchestra\Testbench\TestCase');eval('namespace Illuminate\Foundation\Testing;trait RefreshDatabase {}');require $argv[1].'/ModelSerializationTest.php';
$capsule->getDatabaseManager()->setDefaultConnection('write');$db->statement('CREATE TABLE users (id INTEGER PRIMARY KEY AUTOINCREMENT,email TEXT,ulid TEXT)');
$methods=['testItSerializesAnEmptyCollection','testItSerializesACollectionInCorrectOrder','testItCanUnserializeACollectionInCorrectOrderAndHandleDeletedModels','testItCanUnserializeCustomCollection','testItSerializesTypedProperties','test_serialization_types_empty_custom_eloquent_collection','testItSerializesACollectionUsingQueueableIdentifiers','test_it_users_morphmap_for_serialization','test_it_users_morphmap_for_serialization_of_collection','testItReloadsRelationships','testItReloadsRelationshipsOnlyOnce','testItReloadsNestedRelationships','testItReloadsRelationshipsForCollections','testItReloadsNestedRelationshipsForCollections','testItSerializeUserOnDefaultConnection','testItSerializeUserOnDifferentConnection','testItFailsIfModelsOnMultiConnections','test_it_respects_without_relations_attribute','test_it_respects_without_relations_attribute_applied_to_class','test_it_respects_without_relations_attribute_applied_to_parent_class','testItCanUnserializeNestedRelationshipsWithoutPivot'];
$db->statement('CREATE TABLE roles (id INTEGER PRIMARY KEY AUTOINCREMENT)');$db->statement('CREATE TABLE role_user (user_id INTEGER,role_id INTEGER)');
$db->statement('CREATE TABLE orders (id INTEGER PRIMARY KEY AUTOINCREMENT)');$db->statement('CREATE TABLE products (id INTEGER PRIMARY KEY AUTOINCREMENT)');$db->statement('CREATE TABLE lines (id INTEGER PRIMARY KEY AUTOINCREMENT,order_id INTEGER,product_id INTEGER)');
$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:'],'testing');$testing=$capsule->getConnection('testing');$testing->statement('CREATE TABLE users (id INTEGER PRIMARY KEY AUTOINCREMENT,email TEXT)');$testing->statement('CREATE TABLE roles (id INTEGER PRIMARY KEY AUTOINCREMENT)');$testing->statement('CREATE TABLE role_user (user_id INTEGER,role_id INTEGER)');
$capsule->addConnection(['driver'=>'sqlite','database'=>':memory:'],'custom');$custom=$capsule->getConnection('custom');$custom->statement('CREATE TABLE users (id INTEGER PRIMARY KEY AUTOINCREMENT,email TEXT)');
foreach($methods as$method){\Illuminate\Database\Eloquent\Relations\Relation::morphMap([],false);\Illuminate\Contracts\Database\ModelIdentifier::useMorphMap(false);$expectedException=null;$custom->statement('DELETE FROM users');$custom->statement("DELETE FROM sqlite_sequence WHERE name='users'");$capsule->getDatabaseManager()->setDefaultConnection('write');$expectedQueries=null;$db->disableQueryLog();foreach(['role_user','roles','lines','products','orders']as$table){$db->statement('DELETE FROM '.$table);$db->statement("DELETE FROM sqlite_sequence WHERE name='".$table."'");}if(str_starts_with($method,'test_it_users_morphmap')||str_starts_with($method,'test_it_respects_without_relations')){$capsule->getDatabaseManager()->setDefaultConnection('testing');$testing->statement('DELETE FROM users');$testing->statement("DELETE FROM sqlite_sequence WHERE name='users'");}$db->statement('DELETE FROM users');$db->statement("DELETE FROM sqlite_sequence WHERE name='users'");$assertions=[];try{(new \Illuminate\Tests\Integration\Queue\ModelSerializationTest)->$method();if($expectedException!==null)throw new \RuntimeException('Expected original exception was not thrown.');}catch(\Throwable$failure){if($expectedException===null||get_class($failure)!==get_class($expectedException)||$failure->getMessage()!==$expectedException->getMessage())throw$failure;$assertions[]=['exception',$failure->getMessage()];}if($expectedQueries!==null){$actualQueries=count($db->getQueryLog());if($actualQueries!==$expectedQueries)throw new \RuntimeException('Original database query count failed.');$assertions[]=['queries',$actualQueries];}$cases[]=['kind'=>'original','source'=>$method,'assertions'=>$assertions];}
unlink($argv[1].'/Fixtures/typed-properties.php');rmdir($argv[1].'/Fixtures');
$remaining=array_values(array_filter(get_class_methods(\Illuminate\Tests\Integration\Queue\ModelSerializationTest::class),fn($method)=>str_starts_with($method,'test')&&!in_array($method,$methods,true)));
file_put_contents($argv[2],json_encode(['reference'=>'Real SerializesAndRestoresModelIdentifiers with Eloquent models/collections; class names normalized to short names','remainingMethods'=>$remaining,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
