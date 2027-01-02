<?php
require $argv[3];
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP 8.4.29 required.');
set_error_handler(static function($severity,$message,$file,$line) {throw new ErrorException($message,0,$severity,$file,$line);});
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-view-components'];
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned component runtime changed: '.$file);
if(hash_file('sha256',$argv[1].'/ComponentsTest.php')!==$spec['files']['tests/Console/View/ComponentsTest.php']) throw new RuntimeException('Original component tests changed.');
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4);
putenv('TERMINAL_EMULATOR'); putenv('KONSOLE_VERSION'); putenv('IDEA_INITIAL_DIRECTORY');
$original=Illuminate\Container\Container::getInstance(); $app=new Illuminate\Foundation\Application('/app'); Illuminate\Container\Container::setInstance($app);
$file=fopen($argv[2],'wb'); fwrite($file,"{\"cases\":[\n"); $firstCase=true;
$emit=function($method,$args,$width=80,$decorated=false,$verbosity=32,$minimum=32,$aware=true,$prefix='',$collection=false) use($file,&$firstCase) {
    putenv('COLUMNS='.$width); $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated);
    $output=$aware?new Illuminate\Console\OutputStyle(new Symfony\Component\Console\Input\ArrayInput([]),$buffer):$buffer;
    if($prefix!=='') $output->write($prefix);
    $factory=new Illuminate\Console\View\Components\Factory($output); $error=null; $warnings=[];
    $instance=$collection?new Illuminate\Support\Collection($args[0]):null; $actualArgs=$collection?[$instance]:$args;
    set_error_handler(static function($severity,$message,$file,$line) use (&$warnings) {
        if($severity!==E_DEPRECATED || $message!=='mb_strimwidth(): passing a negative integer to argument #3 ($width) is deprecated' || basename($file)!=='Styles.php') throw new ErrorException($message,0,$severity,$file,$line);
        $warnings[]=$message; return true;
    });
    try {$factory->$method(...[...$actualArgs,$minimum]);} catch(Throwable $failure) {if($failure instanceof ErrorException) throw $failure; $error=$failure->getMessage();} finally {restore_error_handler();}
    $case=compact('method','args','width','decorated','verbosity','minimum','aware','prefix','error','warnings','collection')+['collectionValues'=>$instance?array_values($instance->all()):null,'output'=>$buffer->fetch(),'newline'=>PHP_EOL,'count'=>$aware?$output->newLinesWritten():null];
    fwrite($file,($firstCase?'':",\n").json_encode($case,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)); $firstCase=false;
};
try {
    $values=['The application is in the [production] environment','',null,false,42,'日本 é 😀','  spaced   words.  ',"line\none\ttwo.",'Read /app/file.php!','<info>green</info> & <unknown>x</unknown>','ß á [é]','[first] and [second]...'];
    foreach(['info','success','warn','error','alert'] as $method) foreach($values as $value) foreach([false,true] as $decorated) foreach([false,true] as $aware) $emit($method,[$value],80,$decorated,32,32,$aware);
    foreach(['info','success','warn','error'] as $style) foreach($values as $value) foreach([false,true] as $decorated) $emit('line',[$style,$value],80,$decorated);
    foreach([false,true] as $decorated) foreach([false,true] as $aware) $emit('bulletList',[['[one].','/app/two!',42]],80,$decorated,32,32,$aware,'',true);
    foreach([-1,0,1,4,10,30,150,200] as $width) foreach([false,true] as $decorated) foreach(['alert','twoColumnDetail'] as $method) $emit($method,$method==='alert'?['Long [日本語] message.']:['Long [日本語] label','value!'],$width,$decorated);
    foreach([[],['ls -la','php artisan inspire'],['','  ','tail.'],['[one]','/app/a!',"line\nbreak"],['日本','é','😀'],[null,false,42]] as $elements) foreach([false,true] as $decorated) $emit('bulletList',[$elements],80,$decorated);
    foreach($values as $value) foreach([null,'','value!','日本語','<info>styled</info>'] as $second) foreach([false,true] as $decorated) $emit('twoColumnDetail',[$value,$second],80,$decorated);
    foreach(['','prefix',"prefix\n","prefix\n\n","prefix\n\n\n"] as $prefix) foreach([false,true] as $aware) foreach([false,true] as $decorated) $emit('info',['[Next] message.'],80,$decorated,32,32,$aware,$prefix);
    foreach(['info','alert','bulletList','twoColumnDetail'] as $method) foreach([8,16,32,64,128,256] as $verbosity) foreach([16,32,64,128,256] as $minimum) {
        $args=match($method) {'bulletList'=>[['one','two']],'twoColumnDetail'=>['first','second'],default=>['[Message] text!']};
        $emit($method,$args,80,true,$verbosity,$minimum);
    }
    fwrite($file,"\n]}\n");
} finally {fclose($file); Illuminate\Container\Container::setInstance($original); restore_error_handler();}
