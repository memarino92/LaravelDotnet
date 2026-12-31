<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
foreach ([\Illuminate\Http\Request::class=>'Request.php',\Illuminate\Routing\Route::class=>'Route.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== hash_file('sha256',$argv[1].'/'.$file)) throw new \RuntimeException('Installed request/routing source differs from pin: '.$class);
class ObservedFingerprintRequest extends \Illuminate\Http\Request {
    public function fingerprint() {
        $route=$this->route();
        $row=['methods'=>$route?->methods(),'domain'=>$route?->getDomain(),'uri'=>$route?->uri(),'ip'=>$this->ip()];
        try { $value=parent::fingerprint();$row['result']=$value;return $value; }
        catch (\Throwable $error) { $row['error']=get_class($error);$row['message']=$error->getMessage();throw $error; }
        finally { $GLOBALS['events'][]=$row; }
    }
}
$source=str_replace('use Illuminate\\Http\\Request;', 'use LaravelDotnetReference\\ObservedFingerprintRequest as Request;',file_get_contents($argv[1].'/HttpRequestTest.php'));
file_put_contents($argv[1].'/ReplayRequestFingerprintsTest.php',$source); require $argv[1].'/ReplayRequestFingerprintsTest.php';
$methods=['testFingerprintMethod','testFingerprintWithoutRoute'];$cases=[];
foreach ($methods as $method) {
    $events=[];$expectedExceptionObject=null;
    try { (new \Illuminate\Tests\Http\HttpRequestTest)->$method(); if ($expectedExceptionObject) throw new \RuntimeException('Expected original exception was not thrown.'); }
    catch (\Throwable $error) { if (!$expectedExceptionObject || get_class($error)!==get_class($expectedExceptionObject) || $error->getMessage()!==$expectedExceptionObject->getMessage()) throw $error; }
    $cases[]=['source'=>$method,'events'=>$events];
}
foreach ([['GET'],['HEAD'],['POST'],['GET','POST'],['POST','GET'],['QUERY'],['GET','HEAD','GET']] as $verbs)
foreach (['/','/foo/bar/{id}','/posts/{post:slug?}','/api//posts/','/ümlaut/{id}'] as $uri)
foreach ([null,'example.com','{account}.example.com','api.example.com:8080'] as $domain)
foreach ([null,'127.0.0.1','203.0.113.8','::1','2001:db8::1'] as $ip) {
    $events=[];$request=ObservedFingerprintRequest::create('https://example.com/', 'GET', [], [], [], ['REMOTE_ADDR'=>$ip]);
    $route=new \Illuminate\Routing\Route($verbs,$uri,[]); if ($domain!==null) $route->domain($domain);
    $request->setRouteResolver(fn()=>$route);$request->fingerprint();$cases[]=['source'=>'route-fingerprint-values','events'=>$events];
}
foreach ([['GET'],['POST']] as $verbs) {
    $events=[];$request=ObservedFingerprintRequest::create('http://127.0.0.1/', 'GET', [], [], [], ['REMOTE_ADDR'=>'127.0.0.1']);
    $route=new \Illuminate\Routing\Route($verbs,'api/posts/{post:slug?}',[]);$route->domain('127.0.0.1');
    $request->setRouteResolver(fn()=>$route);$request->fingerprint();$cases[]=['source'=>'grouped-endpoint','events'=>$events];
}
foreach (['*.example.com','example.com:*','[::1]:8080'] as $domain) {
    $events=[];$request=ObservedFingerprintRequest::create('http://127.0.0.1/');
    $route=new \Illuminate\Routing\Route(['GET'],'foo/bar/{id}',[]);$route->domain($domain);
    $request->setRouteResolver(fn()=>$route);$request->fingerprint();$cases[]=['source'=>'multiple-host-adapter','events'=>$events];
}
$events=[];$request=ObservedFingerprintRequest::create('http://127.0.0.1/');$route=new \Illuminate\Routing\Route([],'/',[]);
$request->setRouteResolver(fn()=>$route);$request->fingerprint();$cases[]=['source'=>'empty-method-metadata','events'=>$events];
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
