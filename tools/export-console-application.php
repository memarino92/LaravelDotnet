<?php
namespace LaravelDotnetReference;
require $argv[3];
if (PHP_VERSION!=='8.4.29') throw new \RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-application'];
foreach ($spec['runtimeFiles'] as $file=>$hash)
    if (hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new \RuntimeException('Pinned application source changed: '.$file);
require $argv[1].'/FakeCommandWithInputPrompting.php';
require $argv[1].'/FakeCommandWithArrayInputPrompting.php';
require $argv[1].'/ConsoleApplicationTest.php';
require_once __DIR__.'/native-test-inventory.php';
function definitionObservation($definition) {
    return ['arguments'=>array_values(array_map(fn($argument)=>['name'=>$argument->getName(),'required'=>$argument->isRequired(),'array'=>$argument->isArray(),'description'=>$argument->getDescription(),'default'=>$argument->getDefault()],$definition->getArguments())),
        'options'=>array_values(array_map(fn($option)=>['name'=>$option->getName(),'shortcut'=>$option->getShortcut(),'acceptValue'=>$option->acceptValue(),'valueRequired'=>$option->isValueRequired(),'valueOptional'=>$option->isValueOptional(),'array'=>$option->isArray(),'negatable'=>$option->isNegatable(),'description'=>$option->getDescription(),'default'=>$option->getDefault()],$definition->getOptions()))];
}
$cases=[]; $defaults=null;
foreach (['CommandWithNoAliasViaAttribute','CommandWithAliasViaAttribute','CommandWithNoAliasViaProperty','CommandWithAliasViaProperty'] as $source) {
    $container=new \Illuminate\Foundation\Application;
    $events=new \Illuminate\Events\Dispatcher($container); $started=[];
    $events->listen(\Illuminate\Console\Events\ArtisanStarting::class,function($event) use (&$started) { $started[]=$event->artisan; });
    $application=new \Illuminate\Console\Application($container,$events,'testing');
    if ($defaults===null) $defaults=['name'=>$application->getName(),'version'=>$application->getVersion(),'commands'=>array_keys($application->all()),'definition'=>definitionObservation($application->getDefinition())];
    $class='Illuminate\\Tests\\Console\\'.$source;
    $resolved=$application->resolve($class); $application->setContainerCommandLoader();
    $primary=$application->get('command-name'); $alias=null; $error=null;
    try { $alias=$application->get('command-alias'); }
    catch (\Symfony\Component\Console\Exception\CommandNotFoundException $failure) { $error=['type'=>class_basename($failure),'message'=>$failure->getMessage()]; }
    $registered=[];
    foreach ($application->all() as $name=>$command) if ($command instanceof $class) $registered[]=$name;
    $cases[]=['source'=>$source,'resolveReturnedNull'=>$resolved===null,'startingCount'=>count($started),'startingApplicationSame'=>count($started)===1 && $started[0]===$application,'name'=>$primary->getName(),'aliases'=>$primary->getAliases(),'registeredNames'=>$registered,'aliasSame'=>$alias===null ? null : $alias===$primary,'aliasError'=>$error];
}
$methods=NativeTestInventory::fromSource(file_get_contents($argv[1].'/ConsoleApplicationTest.php'),'ConsoleApplicationTest');
file_put_contents($argv[2],json_encode(['reference'=>'Native application construction/default definitions and four actual class/property/attribute registration observations are captured. These observations do not emulate execution, prompting or source discovery. The separate native runner executes all fourteen original application methods unchanged, including its isolated kernel discovery case. CLR application implementation remains in progress.','integrationRunner'=>'tools/test-native-framework.ps1 -Suite console-application','integrationMethods'=>$methods,'defaults'=>$defaults,'registrations'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
