<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['named-rate-limits']['installedFiles']as$file=>$hash)
 if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Named limiter source differs from pin: '.$file);
$depth=0;
function value($value){
 if($value instanceof \UnitEnum)return ['type'=>'enum','class'=>(new \ReflectionClass($value))->getShortName(),'name'=>$value->name];
 if($value instanceof \Closure)return ['type'=>'callback'];
 if($value instanceof \Illuminate\Cache\RateLimiting\Limit)return ['type'=>$value instanceof \Illuminate\Cache\RateLimiting\Unlimited?'unlimited':($value instanceof \Illuminate\Cache\RateLimiting\GlobalLimit?'global-limit':'limit'),'key'=>$value->key,'maxAttempts'=>$value->maxAttempts,'decaySeconds'=>$value->decaySeconds,'after'=>$value->afterCallback!==null,'response'=>$value->responseCallback!==null];
 if(is_array($value))return array_map(value(...),$value);
 return$value;
}
class Assertions {
 public function createStub($class){if($class!==\Illuminate\Contracts\Cache\Repository::class)throw new \RuntimeException('Unexpected stub.');return new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore);}
 public function assertSame($expected,$actual){if($expected!==$actual)throw new \RuntimeException('Original named limiter assertion failed.');}
 public function assertFalse($value){$this->assertSame(false,$value);}public function assertNotNull($value){if($value===null)throw new \RuntimeException('Original not-null assertion failed.');}
 public function assertNotSame($expected,$actual){if($expected===$actual)throw new \RuntimeException('Original inequality assertion failed.');}
 public function assertArrayHasKey($key,$values){if(!array_key_exists($key,$values))throw new \RuntimeException('Original registration assertion failed.');}
}
class_alias(Assertions::class,'PHPUnit\Framework\TestCase');
class ObservedLimiter extends \Illuminate\Cache\RateLimiter {
 public function for($name,\Closure $callback){$GLOBALS['events'][]=['op'=>'register','name'=>value($name)];return parent::for($name,$callback);}
 public function limiter($name){$callback=parent::limiter($name);$GLOBALS['events'][]=['op'=>'lookup','name'=>value($name),'exists'=>$callback!==null];
  return$callback===null?null:function(...$arguments)use($callback){$result=$callback(...$arguments);$GLOBALS['events'][]=['op'=>'resolve','arguments'=>$arguments,'result'=>value($result)];return$result;};}
 public function tooManyAttempts($key,$maxAttempts){$result=parent::tooManyAttempts($key,$maxAttempts);$GLOBALS['events'][]=['op'=>'too-many','key'=>$key,'maxAttempts'=>$maxAttempts,'result'=>$result];return$result;}
 public function hit($key,$decaySeconds=60){$result=parent::hit($key,$decaySeconds);$GLOBALS['events'][]=['op'=>'hit','key'=>$key,'decaySeconds'=>$decaySeconds,'result'=>$result];return$result;}
 public static function macro($name,$macro){parent::macro($name,$macro);$GLOBALS['events'][]=['op'=>'macro','name'=>$name];}
 public function __call($name,$arguments){$result=parent::__call($name,$arguments);$GLOBALS['events'][]=['op'=>'macro-invoke','name'=>$name,'arguments'=>$arguments,'result'=>value($result)];return$result;}
}
class ObservedLimit extends \Illuminate\Cache\RateLimiting\Limit {
 public function __construct($key='',int $maxAttempts=60,int $decaySeconds=60){parent::__construct($key,$maxAttempts,$decaySeconds);if($GLOBALS['depth']===0)$GLOBALS['events'][]=['op'=>'construct','kind'=>'limit','arguments'=>[$key,$maxAttempts,$decaySeconds],'result'=>value($this)];}
 public static function record($method,$arguments,$invoke){$GLOBALS['depth']++;try{$result=$invoke();}finally{$GLOBALS['depth']--;}$GLOBALS['events'][]=['op'=>'factory','method'=>$method,'arguments'=>$arguments,'result'=>value($result)];return$result;}
}
$declaration='namespace LaravelDotnetReference;class FactoryLimit extends ObservedLimit {';
foreach(['perSecond','perMinute','perMinutes','perHour','perDay','none']as$method)$declaration.='public static function '.$method.'(...$arguments){return self::record("'.$method.'",$arguments,fn()=>parent::'.$method.'(...$arguments));}';
$declaration.='}';eval($declaration);
class ObservedGlobalLimit extends \Illuminate\Cache\RateLimiting\GlobalLimit {public function __construct(int $maxAttempts,int $decaySeconds=60){parent::__construct($maxAttempts,$decaySeconds);$GLOBALS['events'][]=['op'=>'construct','kind'=>'global-limit','arguments'=>[$maxAttempts,$decaySeconds],'result'=>value($this)];}}
$source=str_replace(['use Illuminate\Cache\RateLimiting\Limit;','use Illuminate\Cache\RateLimiting\GlobalLimit;'],['use LaravelDotnetReference\FactoryLimit as Limit;','use LaravelDotnetReference\ObservedGlobalLimit as GlobalLimit;'],file_get_contents($argv[1].'/LimitTest.php'));
file_put_contents($argv[1].'/ReplayLimitTest.php',$source);require $argv[1].'/ReplayLimitTest.php';
$source=str_replace('use Illuminate\Cache\RateLimiter;','use LaravelDotnetReference\ObservedLimiter as RateLimiter;',file_get_contents($argv[1].'/RateLimiterTest.php'));
file_put_contents($argv[1].'/ReplayRateLimiterTest.php',$source);require $argv[1].'/ReplayRateLimiterTest.php';
\Illuminate\Support\Carbon::setTestNow('2026-01-31T12:00:00+00:00');$originalMethods=[];$cases=[];
$events=[];(new \Illuminate\Tests\Cache\LimitTest)->testConstructors();$originalMethods[]='LimitTest::testConstructors';$cases[]=['source'=>'LimitTest::testConstructors','events'=>$events];
$class=\Illuminate\Tests\Cache\RateLimiterTest::class;$originalMethods[]='RateLimiterTest::testRegisterNamedRateLimiter';
foreach($class::registerNamedRateLimiterDataProvider()as$name=>$arguments){$events=[];(new$class)->testRegisterNamedRateLimiter(...$arguments);$cases[]=['source'=>'RateLimiterTest::testRegisterNamedRateLimiter:'.$name,'events'=>$events];}
foreach(['testShouldUseOriginKeyAsPrefixWhenMultipleLimiterWithSameKey','testMacroable']as$method){$events=[];(new$class)->$method();$originalMethods[]='RateLimiterTest::'.$method;$cases[]=['source'=>'RateLimiterTest::'.$method,'events'=>$events];ObservedLimiter::flushMacros();}
foreach(['',null,false,true,0,1,'0','user',1.5,[],['user']]as$key){
 $limit=new \Illuminate\Cache\RateLimiting\Limit($key,3,60);$diagnostics=[];
 set_error_handler(function($severity,$message)use(&$diagnostics){if($severity!==E_WARNING||$message!=='Array to string conversion')throw new \ErrorException($message,0,$severity);$diagnostics[]=$message;return true;});
 try{$result=$limit->fallbackKey();}finally{restore_error_handler();}
 $cases[]=['source'=>'fallback-key-values','key'=>$key,'result'=>$result,'diagnostics'=>$diagnostics];
}
$cases[]=['source'=>'unlimited-value','result'=>value(\Illuminate\Cache\RateLimiting\Limit::none())];
$limit=(new \Illuminate\Cache\RateLimiting\Limit)->by('user')->after(fn($response)=>true)->response(fn()=>429);
$cases[]=['source'=>'limit-option-values','result'=>value($limit),'afterResult'=>($limit->afterCallback)(null),'responseResult'=>($limit->responseCallback)()];
foreach([['user','user'],['',''],[0,'0'],[false,'0'],[null,''],['a','b','a'],['1',1,true],['x','y']]as$keys){
 $limiter=new \Illuminate\Cache\RateLimiter(new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore));
 $limiter->for('matrix',fn()=>array_map(fn($key)=>\Illuminate\Cache\RateLimiting\Limit::perSecond(3)->by($key),$keys));
 $cases[]=['source'=>'duplicate-key-values','keys'=>$keys,'result'=>value($limiter->limiter('matrix')())];
}
$limiter=new \Illuminate\Cache\RateLimiter(new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore));$shared=\Illuminate\Cache\RateLimiting\Limit::perSecond(3)->by('shared');
$limiter->for('shared',fn()=>[$shared,$shared]);$first=value($limiter->limiter('shared')());$second=value($limiter->limiter('shared')());
$cases[]=['source'=>'shared-limit-values','first'=>$first,'second'=>$second];
$wide=new \Illuminate\Cache\RateLimiter(new \Illuminate\Cache\Repository(new \Illuminate\Cache\ArrayStore));$decay=2147483689;
$cases[]=['source'=>'wide-window-value','decaySeconds'=>$decay,'hit'=>$wide->hit('wide',$decay),'availableIn'=>$wide->availableIn('wide'),'remaining'=>$wide->remaining('wide',PHP_INT_MAX)];
\Illuminate\Support\Carbon::setTestNow();
file_put_contents($argv[2],json_encode(['originalMethods'=>$originalMethods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
