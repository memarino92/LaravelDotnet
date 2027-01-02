<?php
require $argv[3];
set_error_handler(static function(int $severity,string $message,string $file,int $line): never {throw new ErrorException($message,0,$severity,$file,$line);});
if(PHP_VERSION!=='8.4.29') throw new RuntimeException('Pinned PHP required.');
$spec=json_decode(file_get_contents(__DIR__.'/reference-framework/suites.json'),true,flags:JSON_THROW_ON_ERROR)['console-view-components'];
foreach($spec['runtimeFiles'] as $file=>$hash) if(hash_file('sha256',__DIR__.'/reference-framework/vendor/'.$file)!==$hash) throw new RuntimeException('Pinned question runtime changed: '.$file);
if(hash_file('sha256',$argv[1].'/ComponentsTest.php')!==$spec['files']['tests/Console/View/ComponentsTest.php']) throw new RuntimeException('Original component tests changed.');
Symfony\Component\Console\Terminal::setColorMode(Symfony\Component\Console\Output\AnsiColorMode::Ansi4); Symfony\Component\Console\Helper\QuestionHelper::disableStty();
putenv('TERMINAL_EMULATOR'); putenv('KONSOLE_VERSION'); putenv('IDEA_INITIAL_DIRECTORY');
$file=fopen($argv[2],'wb'); fwrite($file,"{\"cases\":[\n");$first=true;
$emit=function($method,$text,$default,$answer,$interactive=true,$decorated=false,$extra=[],$prefix='',$verbosity=32) use ($file,&$first) {
    putenv('COLUMNS=80');$input=new Symfony\Component\Console\Input\ArrayInput([]);$stream=fopen('php://memory','r+');fwrite($stream,$answer);rewind($stream);$input->setStream($stream);$input->setInteractive($interactive);
    $buffer=new Symfony\Component\Console\Output\BufferedOutput($verbosity,$decorated);$output=new Illuminate\Console\OutputStyle($input,$buffer);if($prefix!=='')$output->write($prefix);$factory=new Illuminate\Console\View\Components\Factory($output);$calls=0;$result=null;$error=null;
    try {$result=match($method) {
        'ask'=>$factory->ask($text,$default,$extra['multiline']??false),
        'confirm'=>$factory->confirm($text,$default),
        'secret'=>$factory->secret($text,$extra['fallback']??true),
        'completionValues'=>$factory->askWithCompletion($text,['apple','apricot'],$default),
        'completionCallback'=>$factory->askWithCompletion($text,function($prefix) use (&$calls) {$calls++;return ['apple','apricot'];},$default),
        'choice'=>$factory->choice($text,$extra['choices'],$default,$extra['attempts']??null,$extra['multiple']??false),
    };} catch(Throwable $failure) {$error=$failure->getMessage();}
    $remaining=stream_get_contents($stream);fclose($stream);
    $case=compact('method','text','default','answer','interactive','decorated','extra','prefix','verbosity','calls','result','error','remaining')+['output'=>$buffer->fetch(),'afterInteractive'=>$input->isInteractive(),'count'=>$output->newLinesWritten(),'newline'=>PHP_EOL,'windows'=>PHP_OS_FAMILY==='Windows'];$case['extra']=(object)$extra;
    fwrite($file,($first?'':",\n").json_encode($case,JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR));$first=false;
};
try {
    foreach(['ask','completionValues','completionCallback'] as $method) foreach([null,'','default','<info>default</info>\\'] as $default) foreach(["answer\nrest\n","\nrest",''," \t value \r\nrest"] as $answer) foreach([false,true] as $interactive) foreach([false,true] as $decorated) $emit($method,'Question [value]',$default,$answer,$interactive,$decorated);
    foreach([false,true] as $default) foreach(["yes\nrest","Yup\nrest","no\nrest","0\nrest","\nrest",''] as $answer) foreach([false,true] as $interactive) foreach([false,true] as $decorated) $emit('confirm','Proceed?',$default,$answer,$interactive,$decorated);
    foreach([false,true] as $fallback) foreach(["secret\nrest"," \t secret \r\nrest","\nrest",''] as $answer) foreach([false,true] as $interactive) foreach([false,true] as $decorated) $emit('secret','Password:',null,$answer,$interactive,$decorated,['fallback'=>$fallback]);
    foreach([null,'fallback'] as $default) foreach(["one\ntwo\x04rest",'',"\x04","one\ntwo", " \n\t \x04rest"] as $answer) foreach([false,true] as $interactive) foreach([false,true] as $decorated) $emit('ask','Multiline',$default,$answer,$interactive,$decorated,['multiline'=>true]);
    $sets=[['a','b'],[2=>'two',5=>'five'],['one'=>'First','two'=>'Second'],['same','same'],['1',1,'two']];
    foreach($sets as $choices) foreach([null,0,'1','bad'] as $default) foreach(["0\nrest","1\nrest","a\nrest","same\nrest","bad\n1\nrest", "\nrest",''] as $answer) foreach([false,true] as $decorated) $emit('choice','Choose',$default,$answer,true,$decorated,['choices'=>$choices,'attempts'=>2]);
    foreach([false,true] as $interactive) foreach([false,true] as $decorated) foreach(['0,1','1,0','0,0','bad,1','0,',''] as $default) $emit('choice','Choose several',$default,"\nrest",$interactive,$decorated,['choices'=>['a','b'],'multiple'=>true,'attempts'=>1]);
    foreach(['',"prefix","prefix\n","prefix\n\n","<info>green</info>"] as $prefix) foreach([8,16,32,64,256] as $verbosity) $emit('ask','Question',null,"answer\nrest",true,true,[],$prefix,$verbosity);
    foreach([false,true] as $decorated) foreach([4093,4094,4095,4096] as $length) $emit('secret','Long secret',null,str_repeat('x',$length)."\nrest",true,$decorated);
    foreach([false,true] as $decorated) foreach(["one\rtwo\nrest", "one\0two\nrest", "<info>data</info>\nrest"] as $answer) $emit('ask','Literal input',null,$answer,true,$decorated);
    foreach([false,true] as $decorated) foreach(['?',':','!','.','',"Path\\"] as $text) $emit('ask',$text,null,"value\nrest",true,$decorated);
    fwrite($file,"\n]}\n");
} finally {fclose($file);}
